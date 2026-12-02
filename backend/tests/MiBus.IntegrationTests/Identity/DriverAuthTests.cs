using System.Net;
using System.Text.Json;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.IntegrationTests.Database;

namespace MiBus.IntegrationTests.Identity;

public sealed class DriverAuthTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task FirstLogin_BindsTheDevice_AndReturnsTokens()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        var deviceId = "android-" + TestData.Unique();

        using var response = await LoginAsync(client, driver.Ci.ToLowerInvariant().Insert(2, " "), driver.Pin, deviceId, deviceModel: "Pixel 10 Pro XL");
        var session = await response.ReadAsync<DriverSessionResponse>(_ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(driver.Id, session.Driver.Id);
        Assert.Equal(tenant.Id, session.Driver.Tenant.Id);
        Assert.Equal(tenant.Name, session.Driver.Tenant.Name);
        Assert.Equal(3, session.AccessToken.Split('.').Length);
        Assert.True(session.AccessTokenExpiresAt <= api.Clock.Now.AddMinutes(15).AddSeconds(1));
        Assert.True(session.RefreshTokenExpiresAt > api.Clock.Now.AddDays(29));
        Assert.Equal(deviceId, await database.AdminScalarAsync<string>("SELECT device_id FROM drivers WHERE id = @id", driver.Id, _ct));
        Assert.Equal("Pixel 10 Pro XL", await database.AdminScalarAsync<string>("SELECT device_model FROM drivers WHERE id = @id", driver.Id, _ct));
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.DriverDeviceBound, driver.Id, _ct));

        var claims = DecodePayload(session.AccessToken);
        Assert.Equal("mibus-driver", claims.GetProperty("aud").GetString());
        Assert.Equal("Driver", claims.GetProperty("role").GetString());
        Assert.Equal(driver.Id.ToString(), claims.GetProperty("driver_id").GetString());
        Assert.Equal(deviceId, claims.GetProperty("device_id").GetString());
        Assert.Equal(tenant.Id.ToString(), claims.GetProperty("tenant_id").GetString());
        Assert.False(claims.TryGetProperty("bus_id", out _));
    }

    [Fact]
    public async Task Login_FromAnotherDevice_Returns403DeviceNotLinked()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct, deviceId: "phone-a");

        using var other = await LoginAsync(client, driver.Ci, driver.Pin, "phone-b");
        using var same = await LoginAsync(client, driver.Ci, driver.Pin, "phone-a");

        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Equal("device-not-linked", await other.ProblemTypeAsync(_ct));
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
    }

    [Fact]
    public async Task SameDevice_CanBeLinkedToTwoDrivers()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var first = await database.CreateDriverAsync(tenant.Id, _ct);
        var second = await database.CreateDriverAsync(tenant.Id, _ct, pin: "135790");
        var sharedPhone = "shared-" + TestData.Unique();

        using var firstLogin = await LoginAsync(client, first.Ci, first.Pin, sharedPhone);
        using var secondLogin = await LoginAsync(client, second.Ci, second.Pin, sharedPhone);
        using var firstAgain = await LoginAsync(client, first.Ci, first.Pin, sharedPhone);

        Assert.Equal(HttpStatusCode.OK, firstLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstAgain.StatusCode);
    }

    [Fact]
    public async Task CiInTwoTenants_WithValidPinInBoth_RequiresTenantSelection()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var ci = "S" + TestData.Unique();
        var a = await database.CreateTenantAsync(_ct);
        var b = await database.CreateTenantAsync(_ct);
        var inA = await database.CreateDriverAsync(a.Id, _ct, ci: ci);
        await database.CreateDriverAsync(b.Id, _ct, ci: ci);

        using var wrongPin = await LoginAsync(client, ci, "999999", "phone-s");
        using var ambiguous = await LoginAsync(client, ci, IdentitySeed.DefaultPin, "phone-s");
        using var selected = await LoginAsync(client, ci, IdentitySeed.DefaultPin, "phone-s", tenantSlug: a.Slug);
        using var document = JsonDocument.Parse(await ambiguous.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPin.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, ambiguous.StatusCode);
        Assert.Equal("tenant-selection-required", document.RootElement.GetProperty("type").GetString());
        var slugs = document.RootElement.GetProperty("tenants").EnumerateArray().Select(t => t.GetProperty("slug").GetString()).ToList();
        Assert.Equal(2, slugs.Count);
        Assert.Contains(a.Slug, slugs);
        Assert.Contains(b.Slug, slugs);
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        Assert.Equal(inA.Id, (await selected.ReadAsync<DriverSessionResponse>(_ct)).Driver.Id);
    }

    [Fact]
    public async Task CiInTwoTenants_WithPinValidInOnlyOne_LogsIntoThatOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var ci = "P" + TestData.Unique();
        var a = await database.CreateTenantAsync(_ct);
        var b = await database.CreateTenantAsync(_ct);
        await database.CreateDriverAsync(a.Id, _ct, ci: ci, pin: "111111");
        var inB = await database.CreateDriverAsync(b.Id, _ct, ci: ci, pin: "222222");

        using var response = await LoginAsync(client, ci, "222222", "phone-p");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(inB.Id, (await response.ReadAsync<DriverSessionResponse>(_ct)).Driver.Id);
    }

    [Theory]
    [InlineData("Suspended", "Active", "driver-suspended")]
    [InlineData("Active", "Suspended", "tenant-suspended")]
    public async Task Login_Suspended_Returns403(string driverStatus, string tenantStatus, string expectedType)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct, status: tenantStatus);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct, status: driverStatus);

        using var response = await LoginAsync(client, driver.Ci, driver.Pin, "phone-x");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(expectedType, await response.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task Login_FiveWrongPins_LocksTheDriver()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await LoginAsync(client, driver.Ci, "000000", "phone-l");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await LoginAsync(client, driver.Ci, driver.Pin, "phone-l");

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.DriverLockedOut, driver.Id, _ct));
    }

    [Fact]
    public async Task Refresh_Rotates_AndReusingAfterTheGracePeriodRevokesTheFamily()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (session, deviceId) = await SignInDriverAsync(api, client);

        using var rotatedResponse = await RefreshAsync(client, session.RefreshToken, deviceId);
        var rotated = await rotatedResponse.ReadAsync<DriverSessionResponse>(_ct);
        api.Clock.Advance(TimeSpan.FromMinutes(3));
        using var replay = await RefreshAsync(client, session.RefreshToken, deviceId);
        using var afterReplay = await RefreshAsync(client, rotated.RefreshToken, deviceId);

        Assert.Equal(HttpStatusCode.OK, rotatedResponse.StatusCode);
        Assert.NotEqual(session.RefreshToken, rotated.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("invalid-refresh-token", await replay.ProblemTypeAsync(_ct));
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Refresh_ResendingTheJustRotatedToken_FromTheSameDevice_RotatesAgain()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (session, deviceId) = await SignInDriverAsync(api, client);

        using var lostResponse = await RefreshAsync(client, session.RefreshToken, deviceId);
        var lost = await lostResponse.ReadAsync<DriverSessionResponse>(_ct);
        api.Clock.Advance(TimeSpan.FromSeconds(90));
        using var retryResponse = await RefreshAsync(client, session.RefreshToken, deviceId);
        var retry = await retryResponse.ReadAsync<DriverSessionResponse>(_ct);
        using var retryUsed = await RefreshAsync(client, retry.RefreshToken, deviceId);
        using var lostUsed = await RefreshAsync(client, lost.RefreshToken, deviceId);

        Assert.Equal(HttpStatusCode.OK, lostResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.NotEqual(lost.RefreshToken, retry.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, retryUsed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, lostUsed.StatusCode);
    }

    [Fact]
    public async Task Refresh_ResendingTheJustRotatedToken_FromAnotherDevice_RevokesTheFamily()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (session, deviceId) = await SignInDriverAsync(api, client);

        using var rotatedResponse = await RefreshAsync(client, session.RefreshToken, deviceId);
        var rotated = await rotatedResponse.ReadAsync<DriverSessionResponse>(_ct);
        using var fromOtherDevice = await RefreshAsync(client, session.RefreshToken, "otro-celular");
        using var afterwards = await RefreshAsync(client, rotated.RefreshToken, deviceId);

        Assert.Equal(HttpStatusCode.Unauthorized, fromOtherDevice.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterwards.StatusCode);
    }

    [Fact]
    public async Task Refresh_ActiveTokenFromAnotherDevice_Fails()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (session, deviceId) = await SignInDriverAsync(api, client);

        using var otherDevice = await RefreshAsync(client, session.RefreshToken, "otro-celular");
        using var original = await RefreshAsync(client, session.RefreshToken, deviceId);

        Assert.Equal(HttpStatusCode.Unauthorized, otherDevice.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, original.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshToken()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (session, deviceId) = await SignInDriverAsync(api, client);

        using var logout = await client.PostJsonAsync("/driver/auth/logout", new { refreshToken = session.RefreshToken }, _ct, origin: null);
        using var unknown = await client.PostJsonAsync("/driver/auth/logout", new { refreshToken = "desconocido" }, _ct, origin: null);
        using var refresh = await RefreshAsync(client, session.RefreshToken, deviceId);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Theory]
    [InlineData("UPDATE drivers SET status = 'Suspended', security_stamp = 'rotada' WHERE id = @id")]
    [InlineData("UPDATE drivers SET pin_hash = 'otro', security_stamp = 'rotada' WHERE id = @id")]
    [InlineData("UPDATE drivers SET device_id = NULL, device_bound_at = NULL WHERE id = @id")]
    public async Task Refresh_AfterSuspensionPinResetOrUnbinding_Fails(string change)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        using var login = await LoginAsync(client, driver.Ci, driver.Pin, "phone-r");
        var session = await login.ReadAsync<DriverSessionResponse>(_ct);

        await database.ExecuteAsync(change, driver.Id, _ct);
        using var refresh = await RefreshAsync(client, session.RefreshToken, "phone-r");

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Validation_RejectsMalformedPin()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await LoginAsync(client, "1234567", "12ab", "phone");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("6 dígitos", await response.Content.ReadAsStringAsync(_ct), StringComparison.Ordinal);
    }

    internal static JsonElement DecodePayload(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
        return JsonDocument.Parse(Convert.FromBase64String(payload)).RootElement.Clone();
    }

    private async Task<(DriverSessionResponse Session, string DeviceId)> SignInDriverAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        var deviceId = "phone-" + TestData.Unique();
        using var response = await LoginAsync(client, driver.Ci, driver.Pin, deviceId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadAsync<DriverSessionResponse>(_ct), deviceId);
    }

    private Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string ci,
        string pin,
        string deviceId,
        string? deviceModel = null,
        string? tenantSlug = null) =>
        client.PostJsonAsync("/driver/auth/login", new { ci, pin, deviceId, deviceModel, tenantSlug }, _ct, origin: null);

    private Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken, string deviceId) =>
        client.PostJsonAsync("/driver/auth/refresh", new { refreshToken, deviceId }, _ct, origin: null);
}
