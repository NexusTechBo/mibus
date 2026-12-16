using System.Net;
using MiBus.Application.Fleet;
using MiBus.Domain.Fleet;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class DriverAccessTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("pin")]
    [InlineData("unlink")]
    [InlineData("suspend")]
    public async Task AdminActions_InvalidateTheDriverRefreshToken(string action)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var ci = "7" + TestData.Unique(6);
        var deviceId = "phone-" + TestData.Unique();
        using var createdResponse = await client.PostAsAsync("/admin/drivers", admin, _ct, Driver(ci, "Active"));
        var created = await createdResponse.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct);
        var session = await client.DriverLoginAsync(ci, created.Pin, deviceId, _ct);
        var driverId = created.Driver.Id;

        using var response = action switch
        {
            "pin" => await client.PostAsAsync($"/admin/drivers/{driverId}/pin/reset", admin, _ct),
            "unlink" => await client.PostAsAsync($"/admin/drivers/{driverId}/device/unlink", admin, _ct),
            _ => await client.PutLatestAsAsync($"/admin/drivers/{driverId}", admin, _ct, Driver(ci, "Suspended")),
        };

        Assert.True(response.IsSuccessStatusCode, $"{action} respondió {(int)response.StatusCode}.");
        Assert.Equal(HttpStatusCode.Unauthorized, await client.DriverRefreshStatusAsync(session, deviceId, _ct));

        var expectedAction = action switch
        {
            "pin" => "driver.pin_reset",
            "unlink" => "driver.device_unlinked",
            _ => "driver.suspended",
        };
        var audit = await database.AuditAsync(driverId, _ct);
        Assert.Contains(audit, row => row.Action == expectedAction);
        AdminTestKit.AssertHasNoSecrets(audit, created.Pin);
    }

    [Fact]
    public async Task ResetPin_ReturnsANewPinThatReplacesTheOldOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var ci = "7" + TestData.Unique(6);
        using var createdResponse = await client.PostAsAsync("/admin/drivers", admin, _ct, Driver(ci, "Active"));
        var created = await createdResponse.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct);

        using var reset = await client.PostAsAsync($"/admin/drivers/{created.Driver.Id}/pin/reset", admin, _ct);
        var pin = await reset.ExpectAsync<DriverPinResponse>(HttpStatusCode.OK, _ct);
        using var oldPin = await client.PostJsonAsync("/driver/auth/login", new { ci, pin = created.Pin, deviceId = "x-1" }, _ct, origin: null);
        var session = await client.DriverLoginAsync(ci, pin.Pin, "x-1", _ct);

        Assert.Matches("^[0-9]{6}$", pin.Pin);
        Assert.Equal(created.Pin == pin.Pin ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, oldPin.StatusCode);
        Assert.Equal(created.Driver.Id, session.Driver.Id);
    }

    [Fact]
    public async Task SuspendedDriver_CannotLogIn_UntilReactivated()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var ci = "7" + TestData.Unique(6);
        using var createdResponse = await client.PostAsAsync("/admin/drivers", admin, _ct, Driver(ci, "Active"));
        var created = await createdResponse.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct);

        using var suspend = await client.PutLatestAsAsync($"/admin/drivers/{created.Driver.Id}", admin, _ct, Driver(ci, "Suspended"));
        using var blocked = await client.PostJsonAsync("/driver/auth/login", new { ci, pin = created.Pin, deviceId = "s-1" }, _ct, origin: null);
        using var reactivate = await client.PutLatestAsAsync($"/admin/drivers/{created.Driver.Id}", admin, _ct, Driver(ci, "Active"));
        var session = await client.DriverLoginAsync(ci, created.Pin, "s-1", _ct);

        Assert.Equal(DriverStatus.Suspended, (await suspend.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct)).Status);
        Assert.Equal("driver-suspended", await blocked.ProblemTypeAsync(_ct));
        Assert.Equal(DriverStatus.Active, (await reactivate.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct)).Status);
        Assert.Equal(created.Driver.Id, session.Driver.Id);
    }

    private static object Driver(string ci, string status) => new
    {
        fullName = "Roberto Choque",
        ci,
        phone = "70000002",
        licenseNumber = "LIC-" + ci,
        licenseCategory = "B",
        licenseExpiresOn = "2030-06-30",
        status,
    };
}
