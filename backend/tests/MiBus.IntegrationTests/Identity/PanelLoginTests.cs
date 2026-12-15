using System.Net;
using System.Text.Json;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Domain.Identity;
using MiBus.IntegrationTests.Database;

namespace MiBus.IntegrationTests.Identity;

public sealed class PanelLoginTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_MustChangePassword_ReturnsPasswordChangeRequired()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct, mustChangePassword: true, withTotp: false);

        var response = await client.StartLoginAsync(user, _ct);

        Assert.Equal(LoginStatus.PasswordChangeRequired, response.Status);
        Assert.False(string.IsNullOrEmpty(response.ChallengeToken));
        Assert.Null(response.Me);
    }

    [Fact]
    public async Task Login_WithoutTotp_ReturnsMfaSetupRequired()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct, withTotp: false);

        var response = await client.StartLoginAsync(user, _ct);

        Assert.Equal(LoginStatus.MfaSetupRequired, response.Status);
    }

    [Fact]
    public async Task Login_WithTotp_ReturnsMfaRequired_ThenCodeAuthenticatesWithCookies()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct);
        var cookies = new CookieJar();

        var start = await client.StartLoginAsync(user, _ct);
        using var response = await client.PostJsonAsync(
            "/auth/login/mfa",
            new { challengeToken = start.ChallengeToken, code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now) },
            _ct,
            cookies);
        var body = await response.ReadAsync<LoginResponse>(_ct);

        Assert.Equal(LoginStatus.MfaRequired, start.Status);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LoginStatus.Authenticated, body.Status);
        Assert.Null(body.ChallengeToken);
        Assert.Equal(user.Id, body.Me!.Id);
        Assert.Equal(UserRole.TenantAdmin, body.Me.Role);
        Assert.Equal(tenant.Slug, body.Me.Tenant!.Slug);
        SessionExpiry.AssertMatchesAccessToken(body.Me.SessionExpiresAt, body.Me.SessionExpiresInSeconds, api.Clock.Now);
        Assert.InRange(body.Me.SessionExpiresInSeconds, 899, 900);

        var setCookies = response.Headers.GetValues("Set-Cookie").ToList();
        var access = Assert.Single(setCookies, c => c.StartsWith("__Host-mibus_at=", StringComparison.Ordinal));
        var refresh = Assert.Single(setCookies, c => c.StartsWith("__Secure-mibus_rt=", StringComparison.Ordinal));
        Assert.Contains("path=/;", access + ";", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/auth", refresh, StringComparison.OrdinalIgnoreCase);
        foreach (var cookie in new[] { access, refresh })
        {
            Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        }

        api.Clock.Advance(TimeSpan.FromMinutes(4));
        using var me = await client.GetWithAsync("/auth/me", _ct, cookies);
        var current = await me.ReadAsync<MeResponse>(_ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(user.Email, current.Email);
        Assert.Equal(body.Me.SessionExpiresAt, current.SessionExpiresAt);
        SessionExpiry.AssertRemaining(current.SessionExpiresAt, current.SessionExpiresInSeconds, api.Clock.Now);
        Assert.InRange(current.SessionExpiresInSeconds, 659, 660);
    }

    [Fact]
    public async Task Login_PlatformAdmin_HasNoTenant()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await api.CreateUserAsync(null, _ct, role: "PlatformAdmin");
        var cookies = await client.SignInAsync(api, admin, _ct);

        using var me = await client.GetWithAsync("/auth/me", _ct, cookies);
        var body = await me.ReadAsync<MeResponse>(_ct);

        Assert.Equal(UserRole.PlatformAdmin, body.Role);
        Assert.Null(body.Tenant);
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("unknown")]
    [InlineData("disabled")]
    public async Task Login_InvalidCredentials_ReturnsGeneric401(string scenario)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct);
        if (scenario == "disabled")
        {
            await database.ExecuteAsync("UPDATE users SET status = 'Disabled' WHERE id = @id", user.Id, _ct);
        }

        var email = scenario == "unknown" ? "nadie@test.bo" : user.Email;
        var password = scenario == "wrong" ? "otra-clave-123" : user.Password;
        using var response = await client.PostJsonAsync("/auth/login", new { email, password }, _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid-credentials", await response.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task Login_SuspendedTenant_Returns403AfterCorrectPassword()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct, status: "Suspended");
        var user = await api.CreateUserAsync(tenant.Id, _ct);

        using var response = await client.PostJsonAsync("/auth/login", new { email = user.Email, password = user.Password }, _ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("tenant-suspended", await response.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task Login_FiveFailures_LocksTheAccountForFifteenMinutes()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await client.PostJsonAsync("/auth/login", new { email = user.Email, password = "otra-clave-123" }, _ct);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await client.PostJsonAsync("/auth/login", new { email = user.Email, password = user.Password }, _ct);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal("invalid-credentials", await locked.ProblemTypeAsync(_ct));
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.UserLockedOut, user.Id, _ct));

        api.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        var afterLockout = await client.StartLoginAsync(user, _ct);
        Assert.Equal(LoginStatus.MfaRequired, afterLockout.Status);
    }

    [Fact]
    public async Task Login_TotpFailuresCountTowardsTheLockout()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct);
        var start = await client.StartLoginAsync(user, _ct);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await client.PostJsonAsync("/auth/login/mfa", new { challengeToken = start.ChallengeToken, code = "000000" }, _ct);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await client.PostJsonAsync(
            "/auth/login/mfa",
            new { challengeToken = start.ChallengeToken, code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now) },
            _ct);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal("invalid-credentials", await locked.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task Login_RateLimit_Returns429()
    {
        await using var api = new IdentityApiFactory(database, loginPermitsPerMinute: 3);
        using var client = api.CreateApiClient();
        var body = new { email = "nadie@test.bo", password = "otra-clave-123" };

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var allowed = await client.PostJsonAsync("/auth/login", body, _ct);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var limited = await client.PostJsonAsync("/auth/login", body, _ct);
        using var driverLimited = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = "123", pin = "123456", deviceId = "device" }, _ct, origin: null);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("too-many-requests", await limited.ProblemTypeAsync(_ct));
        Assert.Equal(HttpStatusCode.TooManyRequests, driverLimited.StatusCode);
    }

    [Fact]
    public async Task InitialPassword_SetsPasswordAndContinuesToMfaSetup()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct, mustChangePassword: true, withTotp: false);
        var start = await client.StartLoginAsync(user, _ct);

        using var sameAsEmail = await client.PostJsonAsync(
            "/auth/password/initial", new { challengeToken = start.ChallengeToken, newPassword = user.Email.ToUpperInvariant() }, _ct);
        using var tooShort = await client.PostJsonAsync(
            "/auth/password/initial", new { challengeToken = start.ChallengeToken, newPassword = "corta" }, _ct);
        using var accepted = await client.PostJsonAsync(
            "/auth/password/initial", new { challengeToken = start.ChallengeToken, newPassword = "una-clave-nueva-larga" }, _ct);
        using var reused = await client.PostJsonAsync(
            "/auth/password/initial", new { challengeToken = start.ChallengeToken, newPassword = "otra-clave-nueva-larga" }, _ct);

        Assert.Equal(HttpStatusCode.BadRequest, sameAsEmail.StatusCode);
        Assert.Contains("newPassword", await sameAsEmail.Content.ReadAsStringAsync(_ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
        Assert.Contains("al menos 10 caracteres", await tooShort.Content.ReadAsStringAsync(_ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(LoginStatus.MfaSetupRequired, (await accepted.ReadAsync<LoginResponse>(_ct)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        Assert.Equal("invalid-challenge", await reused.ProblemTypeAsync(_ct));
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.UserPasswordInitialSet, user.Id, _ct));

        var next = await client.StartLoginAsync(user, _ct, password: "una-clave-nueva-larga");
        Assert.Equal(LoginStatus.MfaSetupRequired, next.Status);
    }

    [Fact]
    public async Task Challenge_ForAnotherPurpose_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct);
        var start = await client.StartLoginAsync(user, _ct);

        using var setup = await client.PostJsonAsync("/auth/mfa/setup", new { challengeToken = start.ChallengeToken }, _ct);
        using var expired = await ExpiredChallengeAsync(api, client, start);

        Assert.Equal(HttpStatusCode.Unauthorized, setup.StatusCode);
        Assert.Equal("invalid-challenge", await setup.ProblemTypeAsync(_ct));
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Equal("invalid-challenge", await expired.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task Validation_ReturnsSpanishProblemWithCamelCaseFields()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.PostJsonAsync("/auth/login/mfa", new { challengeToken = "x", code = "12", recoveryCode = "ABCDEFGHJK" }, _ct);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = document.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("code", out var code));
        Assert.Contains(code.EnumerateArray(), e => e.GetString()!.Contains("solo uno", StringComparison.Ordinal));
    }

    private async Task<HttpResponseMessage> ExpiredChallengeAsync(IdentityApiFactory api, HttpClient client, LoginResponse start)
    {
        api.Clock.Advance(TimeSpan.FromMinutes(6));
        return await client.PostJsonAsync("/auth/login/mfa", new { challengeToken = start.ChallengeToken, code = "123456" }, _ct);
    }
}
