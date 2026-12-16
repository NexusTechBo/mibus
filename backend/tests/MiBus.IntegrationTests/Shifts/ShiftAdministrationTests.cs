using System.Net;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Shifts;

public sealed class ShiftAdministrationTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Operator_CanOpenListAndForceCloseShifts_AndItIsAudited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct, internalNumber: "Q7");
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var other = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var operatorUser = await api.SignInAsAsync(client, fleet.TenantId, "TenantOperator", _ct);

        using var created = await client.PostAsAsync("/admin/shifts", operatorUser, _ct, new { driverId = driver.Id, busId, direction = "Inbound" });
        var shift = await created.ExpectAsync<ShiftDetailResponse>(HttpStatusCode.Created, _ct);
        using var busy = await client.PostAsAsync("/admin/shifts", operatorUser, _ct, new
        {
            driverId = (await database.AddDriverAsync(fleet.TenantId, _ct)).Id,
            busId,
            direction = "Outbound",
        });
        var assignment = await client.GetWithAsync("/driver/me/assignment", _ct, bearer: api.TokenFor(driver));
        var active = await GetAsync<PagedResult<ShiftSummaryResponse>>(client, operatorUser, "/admin/shifts?status=Active");
        var byDriver = await GetAsync<PagedResult<ShiftSummaryResponse>>(client, operatorUser, $"/admin/shifts?driverId={driver.Id}");
        var byNumber = await GetAsync<PagedResult<ShiftSummaryResponse>>(client, operatorUser, "/admin/shifts?q=q7");
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        var closed = await PostAsync<ShiftDetailResponse>(client, operatorUser, $"/admin/shifts/{shift.Id}/force-close", new { note = "Bus con falla mecánica" });
        using var closedAgain = await client.PostAsAsync($"/admin/shifts/{shift.Id}/force-close", operatorUser, _ct, new { });
        var detail = await GetAsync<ShiftDetailResponse>(client, operatorUser, $"/admin/shifts/{shift.Id}");

        Assert.Equal($"/admin/shifts/{shift.Id}", created.Headers.Location?.OriginalString);
        Assert.Equal((operatorUser.User.Id, Direction.Inbound, fleet.InboundRouteId), (shift.StartedByUserId, Assert.Single(shift.Trips).Direction, shift.Trips[0].RouteId));
        Assert.Equal("bus-in-shift", (await busy.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(shift.Id, (await assignment.ExpectAsync<DriverAssignmentResponse>(HttpStatusCode.OK, _ct)).ActiveShift?.Id);
        Assert.Equal(new[] { shift.Id, other.Shift.Id }.Order(), active.Items.Select(s => s.Id).Order());
        Assert.Equal(Direction.Inbound, Assert.Single(byDriver.Items).CurrentDirection);
        Assert.Equal(shift.Id, Assert.Single(byNumber.Items).Id);
        Assert.Equal((ShiftStatus.ForceClosed, (Guid?)operatorUser.User.Id, "Bus con falla mecánica"), (closed.Status, closed.ClosedByUserId, closed.CloseNote));
        Assert.All(closed.Trips, trip => Assert.Equal(closed.EndedAt, trip.EndedAt));
        Assert.Equal("shift-closed", (await closedAgain.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(ShiftStatus.ForceClosed, detail.Status);
        Assert.Equal(
            ["shift.created_by_central", "shift.force_closed"],
            (await database.AuditAsync(shift.Id, _ct)).Select(row => row.Action));
        assignment.Dispose();
    }

    [Fact]
    public async Task SuspendingTheDriver_ForceClosesItsShift_AndStopsTheBroadcast()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await api.SendAsync(driving.Token, Batch(Position(1, api.Clock.Now.AddSeconds(-1))), _ct);
        await receiver.NextLineAsync();
        var driver = await GetAsync<MiBus.Application.Fleet.DriverDetailResponse>(client, admin, $"/admin/drivers/{driving.Driver.Id}");

        using var suspended = await client.PutLatestAsAsync($"/admin/drivers/{driving.Driver.Id}", admin, _ct, new
        {
            fullName = driver.FullName,
            ci = driver.Ci,
            phone = driver.Phone,
            licenseNumber = driver.LicenseNumber,
            licenseCategory = driver.LicenseCategory,
            licenseExpiresOn = driver.LicenseExpiresOn,
            status = "Suspended",
        });
        var after = await api.SendAsync(driving.Token, Batch(Position(2, api.Clock.Now.AddMilliseconds(-500))), _ct);
        var shift = await GetAsync<ShiftDetailResponse>(client, admin, $"/admin/shifts/{driving.Shift.Id}");

        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        Assert.Equal((ShiftStatus.ForceClosed, "Chofer suspendido por la central."), (shift.Status, shift.CloseNote));
        Assert.Equal(new(1, 0, 0, 2, ShiftClosed: true), after with { Neighbors = null, Progress = null });
        Assert.False(receiver.HasPendingLine);
        Assert.Contains(await database.AuditAsync(driving.Shift.Id, _ct), row => row.Action == "shift.force_closed");
    }

    [Theory]
    [InlineData("Workshop", "Bus enviado a taller.")]
    [InlineData("Retired", "Bus dado de baja.")]
    public async Task TakingTheBusOutOfService_ForceClosesItsShift(string status, string note)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
        var bus = await GetAsync<MiBus.Application.Fleet.BusResponse>(client, admin, $"/admin/buses/{driving.BusId}");

        using var updated = await client.PutLatestAsAsync($"/admin/buses/{driving.BusId}", admin, _ct, new
        {
            lineId = bus.LineId,
            plate = bus.Plate,
            internalNumber = bus.InternalNumber,
            vehicleType = bus.VehicleType.ToString(),
            capacity = bus.Capacity,
            status,
        });
        var shift = await GetAsync<ShiftDetailResponse>(client, admin, $"/admin/shifts/{driving.Shift.Id}");
        var assignment = await DriverGetAsync<DriverAssignmentResponse>(client, driving.Token, "/driver/me/assignment");

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal((ShiftStatus.ForceClosed, note), (shift.Status, shift.CloseNote));
        Assert.Null(assignment.ActiveShift);
        Assert.Null(assignment.SuggestedBus);
    }

    [Fact]
    public async Task ShiftsOfAnotherCentral_AreNotFoundAndNotListed()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var foreign = await api.StartDrivingAsync(client, _ct);
        var fleet = await database.CreateFleetAsync(_ct);
        var admin = await api.SignInAsAsync(client, fleet.TenantId, "TenantAdmin", _ct);

        using var get = await client.GetAsAsync($"/admin/shifts/{foreign.Shift.Id}", admin, _ct);
        using var close = await client.PostAsAsync($"/admin/shifts/{foreign.Shift.Id}/force-close", admin, _ct, new { });
        using var open = await client.PostAsAsync("/admin/shifts", admin, _ct, new { driverId = foreign.Driver.Id, busId = foreign.BusId, direction = "Outbound" });
        var list = await GetAsync<PagedResult<ShiftSummaryResponse>>(client, admin, "/admin/shifts");

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, close.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, open.StatusCode);
        Assert.Empty(list.Items);
        Assert.Equal(ShiftStatus.Active, (await DriverGetAsync<DriverShiftResponse>(client, foreign.Token, $"/driver/shifts/{foreign.Shift.Id}")).Status);
    }

    [Fact]
    public async Task DriverToken_CannotUseThePanel_AndListValidatesTheRange()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
        var now = api.Clock.Now;

        using var asDriver = await client.GetWithAsync("/admin/shifts", _ct, bearer: driving.Token);
        using var badRange = await client.GetAsAsync($"/admin/shifts?from={Uri.EscapeDataString(now.ToString("O"))}&to={Uri.EscapeDataString(now.AddDays(-1).ToString("O"))}", admin, _ct);
        var inRange = await GetAsync<PagedResult<ShiftSummaryResponse>>(
            client, admin, $"/admin/shifts?from={Uri.EscapeDataString(now.AddMinutes(-1).ToString("O"))}&to={Uri.EscapeDataString(now.AddMinutes(1).ToString("O"))}");
        var outOfRange = await GetAsync<PagedResult<ShiftSummaryResponse>>(
            client, admin, $"/admin/shifts?from={Uri.EscapeDataString(now.AddMinutes(1).ToString("O"))}");

        Assert.Equal(HttpStatusCode.Forbidden, asDriver.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRange.StatusCode);
        Assert.Equal(driving.Shift.Id, Assert.Single(inRange.Items).Id);
        Assert.Empty(outOfRange.Items);
    }

    [Fact]
    public async Task List_FiltersByLine_AndRejectsAnEmptyLineId()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var onFirstLine = await api.StartDrivingAsync(client, _ct);
        var secondLine = await database.CreateFleetAsync(_ct, onFirstLine.Fleet.TenantId);
        var onSecondLine = await api.StartDrivingAsync(client, _ct, Direction.Inbound, secondLine);
        var operatorUser = await api.SignInAsAsync(client, secondLine.TenantId, "TenantOperator", _ct);

        var first = await GetAsync<PagedResult<ShiftSummaryResponse>>(client, operatorUser, $"/admin/shifts?lineId={onFirstLine.Fleet.LineId}");
        var second = await GetAsync<PagedResult<ShiftSummaryResponse>>(
            client, operatorUser, $"/admin/shifts?lineId={secondLine.LineId}&status=Active&driverId={onSecondLine.Driver.Id}");
        var unknown = await GetAsync<PagedResult<ShiftSummaryResponse>>(client, operatorUser, $"/admin/shifts?lineId={Guid.CreateVersion7()}");
        using var empty = await client.GetAsAsync($"/admin/shifts?lineId={Guid.Empty}", operatorUser, _ct);

        Assert.Equal((onFirstLine.Shift.Id, onFirstLine.Fleet.LineId), (Assert.Single(first.Items).Id, first.Items[0].Line.Id));
        Assert.Equal((onSecondLine.Shift.Id, secondLine.LineId), (Assert.Single(second.Items).Id, second.Items[0].Line.Id));
        Assert.Empty(unknown.Items);
        var problem = await empty.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("lineId", out _));
    }

    [Fact]
    public async Task Buses_ShowTheirActiveShift_OnlyWhileItIsActive()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var fleet = driving.Fleet;
        var idleBusId = await database.AddBusAsync(fleet, _ct);
        var closedShift = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var foreign = await api.StartDrivingAsync(client, _ct);
        var admin = await api.SignInAsAsync(client, fleet.TenantId, "TenantAdmin", _ct);
        var switched = await DriverPostAsync<DriverShiftResponse>(
            client, driving.Token, $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", new { direction = "Inbound" });
        await PostAsync<ShiftDetailResponse>(client, admin, $"/admin/shifts/{closedShift.Shift.Id}/force-close", new { });

        var list = await GetAsync<PagedResult<BusResponse>>(client, admin, $"/admin/buses?lineId={fleet.LineId}");
        var detail = await GetAsync<BusResponse>(client, admin, $"/admin/buses/{driving.BusId}");
        var all = await GetAsync<PagedResult<BusResponse>>(client, admin, "/admin/buses?pageSize=100");
        using var foreignBus = await client.GetAsAsync($"/admin/buses/{foreign.BusId}", admin, _ct);

        var expected = new BusActiveShiftResponse(driving.Shift.Id, driving.Driver.Id, "Chofer de Prueba", Direction.Inbound, driving.Shift.StartedAt);
        Assert.Equal(Direction.Inbound, switched.CurrentTrip?.Direction);
        Assert.Equal(expected, detail.ActiveShift);
        Assert.Equal(expected, list.Items.Single(b => b.Id == driving.BusId).ActiveShift);
        Assert.Null(list.Items.Single(b => b.Id == idleBusId).ActiveShift);
        Assert.Null(list.Items.Single(b => b.Id == closedShift.BusId).ActiveShift);
        Assert.Equal(new[] { driving.BusId, idleBusId, closedShift.BusId }.Order(), all.Items.Select(b => b.Id).Order());
        Assert.Equal([driving.Shift.Id], all.Items.Where(b => b.ActiveShift is not null).Select(b => b.ActiveShift!.Id));
        Assert.Equal(HttpStatusCode.NotFound, foreignBus.StatusCode);
    }

    private async Task<T> GetAsync<T>(HttpClient client, SignedInUser user, string path)
    {
        using var response = await client.GetAsAsync(path, user, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<T> PostAsync<T>(HttpClient client, SignedInUser user, string path, object body)
    {
        using var response = await client.PostAsAsync(path, user, _ct, body);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<T> DriverPostAsync<T>(HttpClient client, string token, string path, object body)
    {
        using var response = await client.PostAsDriverAsync(path, token, body, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<T> DriverGetAsync<T>(HttpClient client, string token, string path)
    {
        using var response = await client.GetWithAsync(path, _ct, bearer: token);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }
}
