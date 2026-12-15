using System.Net;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.IntegrationTests.Database;

namespace MiBus.IntegrationTests.Identity;

public sealed class ConcurrencyTests(PostgresFixture database)
{
    private const int Parallel = 20;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ParallelWrongPins_LockTheDriver()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ =>
            client.PostJsonAsync("/driver/auth/login", new { ci = driver.Ci, pin = "000000", deviceId = "phone-c" }, _ct, origin: null)));
        using var correct = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = driver.Ci, pin = driver.Pin, deviceId = "phone-c" }, _ct, origin: null);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
        Assert.NotNull(await database.AdminScalarAsync<DateTime?>("SELECT lockout_until FROM drivers WHERE id = @id", driver.Id, _ct));
        Assert.InRange(await database.AdminScalarAsync<int>("SELECT failed_login_count FROM drivers WHERE id = @id", driver.Id, _ct), 0, 4);
        Assert.InRange(await database.CountAuditAsync(AuthAuditActions.DriverLockedOut, driver.Id, _ct), 1, Parallel / 5);
        Dispose(responses);
    }

    [Fact]
    public async Task ParallelWrongPasswords_LockTheUser()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ =>
            client.PostJsonAsync("/auth/login", new { email = user.Email, password = "otra-clave-123" }, _ct)));
        using var correct = await client.PostJsonAsync("/auth/login", new { email = user.Email, password = user.Password }, _ct);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
        Assert.NotNull(await database.AdminScalarAsync<DateTime?>("SELECT lockout_until FROM users WHERE id = @id", user.Id, _ct));
        Assert.InRange(await database.AdminScalarAsync<int>("SELECT failed_login_count FROM users WHERE id = @id", user.Id, _ct), 0, 4);
        Assert.InRange(await database.CountAuditAsync(AuthAuditActions.UserLockedOut, user.Id, _ct), 1, Parallel / 5);
        Dispose(responses);
    }

    [Fact]
    public async Task ParallelPanelRefreshes_OneSucceeds_OthersConflict_AndNothingIsRevoked()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);
        var jars = Enumerable.Range(0, 5).Select(_ => cookies.Clone()).ToList();

        var responses = await Task.WhenAll(jars.Select(jar => client.PostJsonAsync("/auth/refresh", null, _ct, jar)));
        var winner = jars[Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.OK)];
        using var next = await client.PostJsonAsync("/auth/refresh", null, _ct, winner);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal("refresh-conflict", await responses.First(r => r.StatusCode == HttpStatusCode.Conflict).ProblemTypeAsync(_ct));
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        var refreshed = await next.ReadAsync<RefreshResponse>(_ct);
        SessionExpiry.AssertMatchesAccessToken(refreshed.SessionExpiresAt, refreshed.SessionExpiresInSeconds, api.Clock.Now);
        Assert.Equal(0L, await RevokedTokensAsync(user.Id));
        Dispose(responses);
    }

    [Fact]
    public async Task ParallelDriverRefreshes_OneSucceeds_OthersConflict_AndTheReturnedTokenStillWorks()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        using var login = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = driver.Ci, pin = driver.Pin, deviceId = "phone-r" }, _ct, origin: null);
        var session = await login.ReadAsync<DriverSessionResponse>(_ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            client.PostJsonAsync("/driver/auth/refresh", new { refreshToken = session.RefreshToken, deviceId = "phone-r" }, _ct, origin: null)));
        var winner = await responses.Single(r => r.StatusCode == HttpStatusCode.OK).ReadAsync<DriverSessionResponse>(_ct);
        using var next = await client.PostJsonAsync(
            "/driver/auth/refresh", new { refreshToken = winner.RefreshToken, deviceId = "phone-r" }, _ct, origin: null);

        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        Assert.Equal(0L, await RevokedTokensAsync(driver.Id));
        Dispose(responses);
    }

    [Fact]
    public async Task ParallelFirstLogins_FromTwoPhones_BindOnlyOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);

        var responses = await Task.WhenAll(new[] { "phone-a", "phone-b", "phone-c", "phone-d" }.Select(deviceId =>
            client.PostJsonAsync("/driver/auth/login", new { ci = driver.Ci, pin = driver.Pin, deviceId }, _ct, origin: null)));
        var boundDevice = await database.AdminScalarAsync<string>("SELECT device_id FROM drivers WHERE id = @id", driver.Id, _ct);

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Forbidden));
        foreach (var rejected in responses.Where(r => r.StatusCode == HttpStatusCode.Forbidden))
        {
            Assert.Equal("device-not-linked", await rejected.ProblemTypeAsync(_ct));
        }

        Assert.NotNull(boundDevice);
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.DriverDeviceBound, driver.Id, _ct));
        Dispose(responses);
    }

    private Task<long> RevokedTokensAsync(Guid subjectId) =>
        database.AdminScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE subject_id = @id AND revoked_at IS NOT NULL", subjectId, _ct);

    private static void Dispose(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
