using System.Net;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.IntegrationTests.Database;

namespace MiBus.IntegrationTests.Identity;

public sealed class PanelSessionTests(PostgresFixture database)
{
    private const string RefreshCookie = "__Secure-mibus_rt";
    private const string AccessCookie = "__Host-mibus_at";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Refresh_RotatesTheRefreshCookie()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);
        var original = cookies[RefreshCookie];
        using var meBefore = await client.GetWithAsync("/auth/me", _ct, cookies);
        var before = await meBefore.ReadAsync<MeResponse>(_ct);

        api.Clock.Advance(TimeSpan.FromMinutes(5));
        using var response = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);
        var refreshed = await response.ReadAsync<RefreshResponse>(_ct);
        using var me = await client.GetWithAsync("/auth/me", _ct, cookies);
        var after = await me.ReadAsync<MeResponse>(_ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(original, cookies[RefreshCookie]);
        Assert.NotNull(cookies[AccessCookie]);
        SessionExpiry.AssertMatchesAccessToken(refreshed.SessionExpiresAt, refreshed.SessionExpiresInSeconds, api.Clock.Now);
        Assert.InRange(refreshed.SessionExpiresInSeconds, 899, 900);
        Assert.True(refreshed.SessionExpiresAt > before.SessionExpiresAt);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(refreshed.SessionExpiresAt, after.SessionExpiresAt);
        SessionExpiry.AssertRemaining(after.SessionExpiresAt, after.SessionExpiresInSeconds, api.Clock.Now);
    }

    [Fact]
    public async Task Refresh_ReusingARotatedToken_RevokesTheWholeFamily()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var stolen = await client.SignInAsync(api, user, _ct);
        var legitimate = stolen.Clone();

        using var rotated = await client.PostJsonAsync("/auth/refresh", null, _ct, legitimate);
        api.Clock.Advance(TimeSpan.FromSeconds(6));
        using var replay = await client.PostJsonAsync("/auth/refresh", null, _ct, stolen);
        using var afterReplay = await client.PostJsonAsync("/auth/refresh", null, _ct, legitimate);

        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("invalid-refresh-token", await replay.ProblemTypeAsync(_ct));
        Assert.Contains(replay.Headers.GetValues("Set-Cookie"), c => c.StartsWith(RefreshCookie + "=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
        Assert.Equal(1L, await database.AdminScalarAsync<long>(
            "SELECT count(*) FROM audit_logs WHERE action = 'refresh_token.replay_detected' AND tenant_id = (SELECT tenant_id FROM users WHERE id = @id)",
            user.Id,
            _ct));
    }

    [Fact]
    public async Task Refresh_AfterAbsoluteLifetime_Fails()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        for (var refresh = 0; refresh < 15; refresh++)
        {
            api.Clock.Advance(TimeSpan.FromHours(11));
            using var slid = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);
            Assert.Equal(HttpStatusCode.OK, slid.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromHours(11));
        using var expired = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);

        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task Refresh_AfterTwelveIdleHours_Fails()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        api.Clock.Advance(TimeSpan.FromHours(12) + TimeSpan.FromSeconds(1));
        using var response = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshTokenAndClearsCookies()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);
        var copy = cookies.Clone();

        using var logout = await client.PostJsonAsync("/auth/logout", null, _ct, cookies);
        using var refresh = await client.PostJsonAsync("/auth/refresh", null, _ct, copy);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.True(cookies.IsEmpty);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_InvalidatesOtherSessionsAndKeepsTheCurrentOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var current = await client.SignInAsync(api, user, _ct);
        var other = await client.SignInAsync(api, user, _ct);

        using var wrongCurrent = await client.PostJsonAsync(
            "/auth/password/change", new { currentPassword = "no-es-la-clave", newPassword = "clave-nueva-segura" }, _ct, current);
        using var changed = await client.PostJsonAsync(
            "/auth/password/change", new { currentPassword = user.Password, newPassword = "clave-nueva-segura" }, _ct, current);
        using var otherRefresh = await client.PostJsonAsync("/auth/refresh", null, _ct, other);
        using var currentRefresh = await client.PostJsonAsync("/auth/refresh", null, _ct, current);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongCurrent.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otherRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentRefresh.StatusCode);
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.UserPasswordChanged, user.Id, _ct));

        var next = await client.StartLoginAsync(user, _ct, password: "clave-nueva-segura");
        Assert.Equal(LoginStatus.MfaRequired, next.Status);
    }

    [Fact]
    public async Task Refresh_AfterUserIsDisabled_Fails()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        await database.ExecuteAsync("UPDATE users SET status = 'Disabled', security_stamp = 'rotada' WHERE id = @id", user.Id, _ct);
        using var response = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_AfterTenantIsSuspended_Fails()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        await database.ExecuteAsync("UPDATE tenants SET status = 'Suspended' WHERE id = @id", tenant.Id, _ct);
        using var response = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
