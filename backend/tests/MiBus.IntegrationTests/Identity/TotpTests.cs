using System.Net;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.IntegrationTests.Database;
using OtpNet;

namespace MiBus.IntegrationTests.Identity;

public sealed class TotpTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WrongCode_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var start = await client.StartLoginAsync(user, _ct);
        var wrong = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now.AddMinutes(10));

        using var response = await client.PostJsonAsync("/auth/login/mfa", new { challengeToken = start.ChallengeToken, code = wrong }, _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid-credentials", await response.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task SameCode_CannotBeReplayed_UntilTheNextStep()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now);

        using var first = await VerifyAsync(api, client, user, code);
        using var replay = await VerifyAsync(api, client, user, code);
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        using var nextStep = await VerifyAsync(api, client, user, IdentitySeed.Totp(user.TotpSecret, api.Clock.Now));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(HttpStatusCode.OK, nextStep.StatusCode);
    }

    [Theory]
    [InlineData(-30, true)]
    [InlineData(30, true)]
    [InlineData(-90, false)]
    [InlineData(90, false)]
    public async Task VerificationWindow_IsOneStepEachSide(int offsetSeconds, bool accepted)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now.AddSeconds(offsetSeconds));

        using var response = await VerifyAsync(api, client, user, code);

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SetupAndConfirm_EnablesMfaReturnsRecoveryCodesAndCookies()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct, withTotp: false);
        var start = await client.StartLoginAsync(user, _ct);
        Assert.Equal(LoginStatus.MfaSetupRequired, start.Status);

        using var setupResponse = await client.PostJsonAsync("/auth/mfa/setup", new { challengeToken = start.ChallengeToken }, _ct);
        var setup = await setupResponse.ReadAsync<MfaSetupResponse>(_ct);
        var secret = Base32Encoding.ToBytes(setup.Secret);

        using var wrong = await client.PostJsonAsync(
            "/auth/mfa/confirm", new { challengeToken = start.ChallengeToken, code = IdentitySeed.Totp(secret, api.Clock.Now.AddMinutes(5)) }, _ct);
        var cookies = new CookieJar();
        using var confirmed = await client.PostJsonAsync(
            "/auth/mfa/confirm", new { challengeToken = start.ChallengeToken, code = IdentitySeed.Totp(secret, api.Clock.Now) }, _ct, cookies);
        var body = await confirmed.ReadAsync<MfaConfirmResponse>(_ct);

        Assert.Equal(HttpStatusCode.OK, setupResponse.StatusCode);
        Assert.StartsWith("otpauth://totp/MiBus%3A", setup.OtpauthUri, StringComparison.Ordinal);
        Assert.Contains("secret=" + setup.Secret, setup.OtpauthUri, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(10, body.RecoveryCodes.Count);
        Assert.All(body.RecoveryCodes, code => Assert.Matches("^[A-Z2-7]{10}$", code));
        Assert.Equal(user.Id, body.Me.Id);
        SessionExpiry.AssertMatchesAccessToken(body.Me.SessionExpiresAt, body.Me.SessionExpiresInSeconds, api.Clock.Now);
        Assert.NotNull(cookies["__Host-mibus_at"]);
        Assert.NotNull(cookies["__Secure-mibus_rt"]);
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.UserMfaEnrolled, user.Id, _ct));
        Assert.NotNull(await database.AdminScalarAsync<DateTime?>("SELECT totp_enabled_at FROM users WHERE id = @id", user.Id, _ct));
        Assert.StartsWith("v1:", await database.AdminScalarAsync<string>("SELECT totp_secret_enc FROM users WHERE id = @id", user.Id, _ct));

        api.Clock.Advance(TimeSpan.FromSeconds(30));
        var again = await client.StartLoginAsync(user, _ct);
        Assert.Equal(LoginStatus.MfaRequired, again.Status);
        using var setupAfterEnrollment = await client.PostJsonAsync("/auth/mfa/setup", new { challengeToken = start.ChallengeToken }, _ct);
        Assert.Equal(HttpStatusCode.Unauthorized, setupAfterEnrollment.StatusCode);
    }

    [Fact]
    public async Task RecoveryCode_IsSingleUse_AndRegeneratingInvalidatesTheOldOnes()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        api.Clock.Advance(TimeSpan.FromSeconds(30));
        using var firstBatchResponse = await client.PostJsonAsync(
            "/auth/mfa/recovery-codes", new { code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now) }, _ct, cookies);
        var firstBatch = (await firstBatchResponse.ReadAsync<RecoveryCodesResponse>(_ct)).RecoveryCodes;

        using var withRecovery = await RecoverAsync(client, user, firstBatch[0].ToLowerInvariant().Insert(5, "-"));
        using var reused = await RecoverAsync(client, user, firstBatch[0]);

        api.Clock.Advance(TimeSpan.FromSeconds(30));
        using var secondBatchResponse = await client.PostJsonAsync(
            "/auth/mfa/recovery-codes", new { code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now) }, _ct, cookies);
        var secondBatch = (await secondBatchResponse.ReadAsync<RecoveryCodesResponse>(_ct)).RecoveryCodes;
        using var oldCode = await RecoverAsync(client, user, firstBatch[1]);
        using var newCode = await RecoverAsync(client, user, secondBatch[0]);

        Assert.Equal(HttpStatusCode.OK, firstBatchResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withRecovery.StatusCode);
        Assert.Equal(LoginStatus.Authenticated, (await withRecovery.ReadAsync<LoginResponse>(_ct)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondBatchResponse.StatusCode);
        Assert.DoesNotContain(firstBatch[1], secondBatch);
        Assert.Equal(HttpStatusCode.Unauthorized, oldCode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newCode.StatusCode);
        Assert.Equal(2, await database.CountAuditAsync(AuthAuditActions.UserRecoveryCodeUsed, user.Id, _ct));
        Assert.Equal(2, await database.CountAuditAsync(AuthAuditActions.UserRecoveryCodesRegenerated, user.Id, _ct));
    }

    [Fact]
    public async Task RegeneratingRecoveryCodes_RequiresAValidCode()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        using var replayed = await client.PostJsonAsync(
            "/auth/mfa/recovery-codes", new { code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now) }, _ct, cookies);
        using var anonymous = await client.PostJsonAsync("/auth/mfa/recovery-codes", new { code = "123456" }, _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private async Task<HttpResponseMessage> VerifyAsync(IdentityApiFactory api, HttpClient client, SeededUser user, string code)
    {
        var start = await client.StartLoginAsync(user, _ct);
        return await client.PostJsonAsync("/auth/login/mfa", new { challengeToken = start.ChallengeToken, code }, _ct);
    }

    private async Task<HttpResponseMessage> RecoverAsync(HttpClient client, SeededUser user, string recoveryCode)
    {
        var start = await client.StartLoginAsync(user, _ct);
        return await client.PostJsonAsync("/auth/login/mfa", new { challengeToken = start.ChallengeToken, recoveryCode }, _ct);
    }
}
