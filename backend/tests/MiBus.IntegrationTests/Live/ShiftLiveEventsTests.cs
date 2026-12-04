using System.Net;
using MiBus.Application.Fleet;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Live;

public sealed class ShiftLiveEventsTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task SwitchDirection_RemovesTheBusFromTheOldGroup_AndTheNextPositionGoesToTheNewOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var outbound = await api.StartReceiverAsync(_ct);
        await using var inbound = await api.StartReceiverAsync(_ct);
        await outbound.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await inbound.JoinLineAsync(driving.Fleet.LineId, Direction.Inbound, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 1900)), _ct);
        await outbound.NextAsync();

        using var switched = await client.PostAsDriverAsync(
            $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct);
        var removed = await outbound.NextRemovedAsync();
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        await api.SendAsync(driving.Token, Batch(OnRoute(2, api.Clock.Now.AddSeconds(-1), northM: 1950, eastM: 100)), _ct);
        var moved = await inbound.NextAsync();

        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        Assert.Equal(new BusRemoved(driving.BusId, driving.Fleet.LineId, Direction.Outbound, BusRemovedReason.DirectionChanged), removed);
        Assert.Equal((driving.BusId, Direction.Inbound), (moved.BusId, moved.Direction));
        Assert.InRange(moved.ProgressM!.Value, 0, 200);
        Assert.Empty(await outbound.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct));
        Assert.False(outbound.HasPending);
    }

    [Fact]
    public async Task EndingTheShift_RemovesTheBus()
    {
        await AssertShiftEndedAsync(async (api, client, driving) =>
        {
            using var response = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        });
    }

    [Fact]
    public async Task ForceClose_RemovesTheBus()
    {
        await AssertShiftEndedAsync(async (api, client, driving) =>
        {
            var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);
            using var response = await client.PostAsAsync($"/admin/shifts/{driving.Shift.Id}/force-close", admin, _ct, new { });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        });
    }

    [Fact]
    public async Task SuspendingTheDriver_RemovesTheBus()
    {
        await AssertShiftEndedAsync(async (api, client, driving) =>
        {
            var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
            using var current = await client.GetAsAsync($"/admin/drivers/{driving.Driver.Id}", admin, _ct);
            var driver = await current.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct);
            using var response = await client.PutAsAsync($"/admin/drivers/{driving.Driver.Id}", admin, _ct, new
            {
                fullName = driver.FullName,
                ci = driver.Ci,
                phone = driver.Phone,
                licenseNumber = driver.LicenseNumber,
                licenseCategory = driver.LicenseCategory,
                licenseExpiresOn = driver.LicenseExpiresOn,
                status = "Suspended",
            });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        });
    }

    [Fact]
    public async Task SendingTheBusToTheWorkshop_RemovesTheBus()
    {
        await AssertShiftEndedAsync(async (api, client, driving) =>
        {
            var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
            using var current = await client.GetAsAsync($"/admin/buses/{driving.BusId}", admin, _ct);
            var bus = await current.ExpectAsync<BusResponse>(HttpStatusCode.OK, _ct);
            using var response = await client.PutAsAsync($"/admin/buses/{driving.BusId}", admin, _ct, new
            {
                lineId = bus.LineId,
                plate = bus.Plate,
                internalNumber = bus.InternalNumber,
                vehicleType = bus.VehicleType.ToString(),
                capacity = bus.Capacity,
                status = "Workshop",
            });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        });
    }

    [Fact]
    public async Task Takeover_RemovesTheBusOfTheReplacedShift()
    {
        await AssertShiftEndedAsync(async (api, client, driving) =>
        {
            var relief = await database.AddDriverAsync(driving.Fleet.TenantId, _ct);
            await client.StartShiftAsync(api.TokenFor(relief), driving.BusId, Direction.Outbound, _ct, takeover: true);
        });
    }

    private async Task AssertShiftEndedAsync(Func<IdentityApiFactory, HttpClient, OnShift, Task> close)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await using var panel = await api.StartReceiverAsync(_ct, accessToken: api.PanelToken(driving.Fleet.TenantId));
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await panel.JoinTenantAsync(_ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 500)), _ct);
        await passenger.NextAsync();

        await close(api, client, driving);

        var expected = new BusRemoved(driving.BusId, driving.Fleet.LineId, Direction.Outbound, BusRemovedReason.ShiftEnded);
        Assert.Equal(expected, await passenger.NextRemovedAsync());
        Assert.Equal(expected, await panel.NextRemovedAsync());
        Assert.Empty(await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct));
        Assert.Empty(await panel.JoinTenantAsync(_ct));
    }
}
