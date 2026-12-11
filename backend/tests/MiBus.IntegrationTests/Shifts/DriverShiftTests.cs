using System.Net;
using System.Text.Json;
using MiBus.Application.Common;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Shifts;

public sealed class DriverShiftTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Shift_FromStartToEnd_OverHttp()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        MoveToMorningInLaPaz(api.Clock);
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct, internalNumber: "12A");
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var token = api.TokenFor(driver);

        using var started = await client.PostAsDriverAsync("/driver/shifts", token, new { busId, direction = "Outbound" }, _ct);
        var shift = await started.ExpectAsync<DriverShiftResponse>(HttpStatusCode.Created, _ct);
        var assignment = await GetAsync<DriverAssignmentResponse>(client, "/driver/me/assignment", token);
        api.Clock.Advance(TimeSpan.FromMinutes(40));
        token = api.TokenFor(driver);
        var switched = await PostAsync<DriverShiftResponse>(client, $"/driver/shifts/{shift.Id}/trips/switch-direction", token, new { direction = "Inbound" });
        var again = await PostAsync<DriverShiftResponse>(client, $"/driver/shifts/{shift.Id}/trips/switch-direction", token, new { direction = "Inbound" });
        api.Clock.Advance(TimeSpan.FromMinutes(35));
        token = api.TokenFor(driver);
        var ended = await PostAsync<DriverShiftResponse>(client, $"/driver/shifts/{shift.Id}/end", token, null);
        var endedAgain = await PostAsync<DriverShiftResponse>(client, $"/driver/shifts/{shift.Id}/end", token, null);
        using var switchAfterEnd = await client.PostAsDriverAsync(
            $"/driver/shifts/{shift.Id}/trips/switch-direction", token, new { direction = "Outbound" }, _ct);
        var afterEnd = await GetAsync<DriverAssignmentResponse>(client, "/driver/me/assignment", token);
        var history = await GetAsync<DriverShiftHistoryResponse>(client, "/driver/shifts?period=Today", token);
        using var lowercase = await client.GetWithAsync("/driver/shifts?period=week", _ct, bearer: token);

        Assert.Equal($"/driver/shifts/{shift.Id}", started.Headers.Location?.OriginalString);
        Assert.Equal((ShiftStatus.Active, busId, "12A", fleet.LineId), (shift.Status, shift.Bus.Id, shift.Bus.InternalNumber, shift.Line.Id));
        Assert.Equal((1, Direction.Outbound, fleet.OutboundRouteId), (shift.CurrentTrip!.Sequence, shift.CurrentTrip.Direction, shift.CurrentTrip.RouteId));
        Assert.Equal(shift.Id, assignment.ActiveShift?.Id);
        Assert.Equal((busId, true), (assignment.SuggestedBus?.Id, assignment.SuggestedBus?.InShift));
        Assert.Equal((2, Direction.Inbound, fleet.InboundRouteId), (switched.CurrentTrip!.Sequence, switched.CurrentTrip.Direction, switched.CurrentTrip.RouteId));
        Assert.Equal((2, 2), (again.CurrentTrip!.Sequence, again.TripCount));
        Assert.Equal((ShiftStatus.Ended, (CurrentTripResponse?)null), (ended.Status, ended.CurrentTrip));
        Assert.Equal(ended.EndedAt, endedAgain.EndedAt);
        Assert.Equal("shift-closed", (await switchAfterEnd.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Null(afterEnd.ActiveShift);
        Assert.Equal((busId, false), (afterEnd.SuggestedBus?.Id, afterEnd.SuggestedBus?.InShift));
        Assert.Equal((1, 2, 75, (double?)null), (history.Totals.Shifts, history.Totals.Trips, history.Totals.DurationMinutes, history.Totals.DistanceKm));
        Assert.Equal(ShiftPeriod.Today, history.Period);
        Assert.Equal(HttpStatusCode.BadRequest, lowercase.StatusCode);
        var item = Assert.Single(history.Shifts.Items);
        Assert.Equal((shift.Id, 2, 75), (item.Id, item.TripCount, item.DurationMinutes));
        Assert.Equal(
            "Outbound:1:true,Inbound:2:true",
            await database.AdminScalarAsync<string>(
                "SELECT string_agg(direction || ':' || sequence || ':' || (ended_at IS NOT NULL), ',' ORDER BY sequence) FROM trips WHERE shift_id = @id",
                shift.Id,
                _ct));
    }

    [Theory]
    [InlineData("Week")]
    [InlineData("Month")]
    public async Task History_AcceptsWeekAndMonth(string period)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);

        var history = await GetAsync<DriverShiftHistoryResponse>(client, $"/driver/shifts?period={period}", driving.Token);

        Assert.Equal(1, history.Totals.Shifts);
        Assert.True(history.From <= driving.Shift.StartedAt);
        Assert.Equal(driving.Shift.Id, Assert.Single(history.Shifts.Items).Id);
    }

    [Fact]
    public async Task Start_WithExpiredLicense_IsRejected_AndLicenseExpiringSoonIsFlagged()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var expired = await database.AddDriverAsync(fleet.TenantId, _ct);
        var expiringToday = await database.AddDriverAsync(fleet.TenantId, _ct);
        var today = BoliviaTime.Today(api.Clock);
        await SetLicenseAsync(expired, today.AddDays(-1));
        await SetLicenseAsync(expiringToday, today);

        using var rejected = await client.PostAsDriverAsync("/driver/shifts", api.TokenFor(expired), new { busId, direction = "Outbound" }, _ct);
        var assignment = await GetAsync<DriverAssignmentResponse>(client, "/driver/me/assignment", api.TokenFor(expiringToday));
        var accepted = await client.StartShiftAsync(api.TokenFor(expiringToday), busId, Direction.Outbound, _ct);

        var problem = await rejected.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct);
        Assert.Equal("license-expired", problem.GetProperty("type").GetString());
        Assert.Contains("venció", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal((true, false), (assignment.Driver.LicenseExpiringSoon, assignment.Driver.LicenseExpired));
        Assert.Equal(ShiftStatus.Active, accepted.Status);
    }

    [Fact]
    public async Task Start_RejectsDriverInShift_UnavailableBus_UnknownBus_AndMissingRoute()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct, withInbound: false);
        var driving = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var workshopBus = await database.AddBusAsync(fleet, _ct, status: "Workshop");
        var freeBus = await database.AddBusAsync(fleet, _ct);
        var foreignBus = await database.AddBusAsync(await database.CreateFleetAsync(_ct), _ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var token = api.TokenFor(driver);

        using var inShift = await client.PostAsDriverAsync("/driver/shifts", driving.Token, new { busId = freeBus, direction = "Outbound" }, _ct);
        using var workshop = await client.PostAsDriverAsync("/driver/shifts", token, new { busId = workshopBus, direction = "Outbound" }, _ct);
        using var foreign = await client.PostAsDriverAsync("/driver/shifts", token, new { busId = foreignBus, direction = "Outbound" }, _ct);
        using var noRoute = await client.PostAsDriverAsync("/driver/shifts", token, new { busId = freeBus, direction = "Inbound" }, _ct);
        using var switchNoRoute = await client.PostAsDriverAsync(
            $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct);
        using var invalid = await client.PostAsDriverAsync("/driver/shifts", token, new { busId = Guid.Empty, direction = "Sideways" }, _ct);

        var driverProblem = await inShift.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("driver-in-shift", driverProblem.GetProperty("type").GetString());
        Assert.Equal(driving.Shift.Id, driverProblem.GetProperty("shiftId").GetGuid());
        Assert.Equal("bus-unavailable", (await workshop.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());
        Assert.True((await foreign.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("busId", out _));
        Assert.Equal("no-published-route", (await noRoute.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());
        Assert.Equal("no-published-route", (await switchNoRoute.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM shifts WHERE driver_id = @id", driver.Id, _ct));
    }

    [Fact]
    public async Task Start_OnABusInShift_RequiresTakeover_ThenReplacesThePreviousShift()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var first = await api.StartDrivingAsync(client, _ct);
        var relief = await database.AddDriverAsync(first.Fleet.TenantId, _ct);
        var reliefToken = api.TokenFor(relief);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(first.Fleet.LineId, Direction.Outbound, _ct);

        using var conflict = await client.PostAsDriverAsync("/driver/shifts", reliefToken, new { busId = first.BusId, direction = "Inbound" }, _ct);
        var problem = await conflict.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        var taken = await client.StartShiftAsync(reliefToken, first.BusId, Direction.Inbound, _ct, takeover: true);
        var previous = await GetAsync<DriverShiftResponse>(client, $"/driver/shifts/{first.Shift.Id}", first.Token);
        var queued = await api.SendAsync(first.Token, Batch(Position(1, api.Clock.Now.AddSeconds(-30))), _ct);

        Assert.Equal("bus-in-shift", problem.GetProperty("type").GetString());
        Assert.Equal("Chofer de Prueba", problem.GetProperty("driverName").GetString());
        Assert.Equal(first.Shift.Bus.InternalNumber, problem.GetProperty("internalNumber").GetString());
        Assert.Equal((ShiftStatus.Active, Direction.Inbound), (taken.Status, taken.CurrentTrip!.Direction));
        Assert.Equal(ShiftStatus.Replaced, previous.Status);
        Assert.Equal(new(1, 0, 0, 1, ShiftClosed: true), queued with { Neighbors = null, Progress = null });
        Assert.False(receiver.HasPendingLine);
        var audit = Assert.Single(await database.AuditAsync(first.Shift.Id, _ct));
        Assert.Equal("shift.taken_over", audit.Action);
        Assert.Equal($"Driver:{relief.Id}", await database.AdminScalarAsync<string>(
            "SELECT actor_type || ':' || actor_id FROM audit_logs WHERE entity_id = @id", first.Shift.Id, _ct));
    }

    [Fact]
    public async Task ShiftsOfAnotherDriverOrCentral_AreNotFound()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var owner = await api.StartDrivingAsync(client, _ct);
        var colleague = api.TokenFor(await database.AddDriverAsync(owner.Fleet.TenantId, _ct));
        var outsider = await api.StartDrivingAsync(client, _ct);

        foreach (var token in new[] { colleague, outsider.Token })
        {
            using var get = await client.GetWithAsync($"/driver/shifts/{owner.Shift.Id}", _ct, bearer: token);
            using var end = await client.PostAsDriverAsync($"/driver/shifts/{owner.Shift.Id}/end", token, null, _ct);
            using var switched = await client.PostAsDriverAsync(
                $"/driver/shifts/{owner.Shift.Id}/trips/switch-direction", token, new { direction = "Inbound" }, _ct);
            Assert.Equal(
                [HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound],
                new[] { get.StatusCode, end.StatusCode, switched.StatusCode });
        }

        Assert.Equal(ShiftStatus.Active, (await GetAsync<DriverShiftResponse>(client, $"/driver/shifts/{owner.Shift.Id}", owner.Token)).Status);
    }

    [Fact]
    public async Task Buses_ListsOnlyActiveBusesOfTheCentral_WithInShift()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var free = await database.AddBusAsync(driving.Fleet, _ct, internalNumber: "Z9");
        await database.AddBusAsync(driving.Fleet, _ct, status: "Workshop");
        await database.AddBusAsync(driving.Fleet, _ct, status: "Retired");
        var inactiveLine = await database.CreateLineAsync(_ct, driving.Fleet.TenantId, lineActive: false);
        await database.AddBusAsync(driving.Fleet, _ct, lineId: inactiveLine.LineId);
        await database.AddBusAsync(await database.CreateFleetAsync(_ct), _ct);

        var all = await GetAsync<PagedResult<DriverBusOptionResponse>>(client, "/driver/buses", driving.Token);
        var filtered = await GetAsync<PagedResult<DriverBusOptionResponse>>(client, "/driver/buses?q=z9", driving.Token);

        Assert.Equal(
            new[] { (driving.BusId, true), (free, false) }.OrderBy(b => b.Item1),
            all.Items.Select(b => (b.Id, b.InShift)).OrderBy(b => b.Item1));
        Assert.Equal(free, Assert.Single(filtered.Items).Id);
    }

    [Fact]
    public async Task Start_ConcurrentlyOnTheSameBusOrByTheSameDriver_OnlyOneWins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var sharedBus = await database.AddBusAsync(fleet, _ct);
        var drivers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => database.AddDriverAsync(fleet.TenantId, _ct)));
        var buses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => database.AddBusAsync(fleet, _ct)));
        var soloToken = api.TokenFor(await database.AddDriverAsync(fleet.TenantId, _ct));

        var sameBus = await Task.WhenAll(drivers.Select(driver =>
            client.PostAsDriverAsync("/driver/shifts", api.TokenFor(driver), new { busId = sharedBus, direction = "Outbound" }, _ct)));
        var sameDriver = await Task.WhenAll(buses.Select(bus =>
            client.PostAsDriverAsync("/driver/shifts", soloToken, new { busId = bus, direction = "Outbound" }, _ct)));

        Assert.Equal(1, sameBus.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(sameBus.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.All(await ProblemTypesAsync(sameBus), type => Assert.Equal("bus-in-shift", type));
        Assert.Equal(1, sameDriver.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(await ProblemTypesAsync(sameDriver), type => Assert.Equal("driver-in-shift", type));
        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM shifts WHERE bus_id = @id AND status = 'Active'", sharedBus, _ct));
        foreach (var response in sameBus.Concat(sameDriver))
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task PanelToken_CannotUseDriverEndpoints_AndSuspendedDriverCannotStart()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var busId = await database.AddBusAsync(fleet, _ct);
        var admin = await api.SignInAsAsync(client, fleet.TenantId, "TenantAdmin", _ct);
        var suspended = await database.AddDriverAsync(fleet.TenantId, _ct);
        await database.ExecuteAsync("UPDATE drivers SET status = 'Suspended' WHERE id = @id", suspended.Id, _ct);

        using var panel = await client.GetAsAsync("/driver/me/assignment", admin, _ct);
        using var anonymous = await client.GetWithAsync("/driver/me/assignment", _ct);
        using var start = await client.PostAsDriverAsync("/driver/shifts", api.TokenFor(suspended), new { busId, direction = "Outbound" }, _ct);

        Assert.Equal(HttpStatusCode.Forbidden, panel.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("driver-unavailable", (await start.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());
    }

    private async Task<T> GetAsync<T>(HttpClient client, string path, string token)
    {
        using var response = await client.GetWithAsync(path, _ct, bearer: token);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<T> PostAsync<T>(HttpClient client, string path, string token, object? body)
    {
        using var response = await client.PostAsDriverAsync(path, token, body, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private Task SetLicenseAsync(TrackingDriver driver, DateOnly expiresOn) =>
        database.ExecuteAsync(
            $"UPDATE drivers SET license_expires_on = '{expiresOn:yyyy-MM-dd}' WHERE id = @id",
            driver.Id,
            _ct);

    private async Task<List<string?>> ProblemTypesAsync(IEnumerable<HttpResponseMessage> responses)
    {
        var types = new List<string?>();
        foreach (var response in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));
            types.Add(document.RootElement.GetProperty("type").GetString());
        }

        return types;
    }

    private static void MoveToMorningInLaPaz(ManualTimeProvider clock)
    {
        var laPaz = clock.Now.ToOffset(TimeSpan.FromHours(-4));
        var morning = new DateTimeOffset(laPaz.Date.AddHours(8), laPaz.Offset);
        if (morning <= laPaz)
        {
            morning = morning.AddDays(1);
        }

        clock.Advance(morning - laPaz);
    }
}
