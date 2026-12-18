using System.Net;
using MiBus.Application.Alerts;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Alerts;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using MiBus.IntegrationTests.Worker;
using Microsoft.Extensions.DependencyInjection;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Alerts;

public sealed class AlertDetectionTests(PostgresFixture database)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task OffRouteForFourMinutes_OpensOneAlert_EvenWithRepeatedOrParallelPasses_AndClosesAfterAMinuteBackOnRoute()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var tenantId = driving.Fleet.TenantId;
        var seq = await DriveAsync(api, driving, 0, 25, i => (200 + (10 * i), 500));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        var first = await worker.DetectAlertsAsync(tenantId, _ct);
        var again = await worker.DetectAlertsAsync(tenantId, _ct);
        var parallel = await Task.WhenAll(worker.DetectAlertsAsync(tenantId, _ct), worker.DetectAlertsAsync(tenantId, _ct));
        var opened = Assert.Single(await AlertsAsync(driving.Shift.Id));

        await DriveAsync(api, driving, seq, 4, i => (450 + (10 * i), 0));
        var tooSoon = await worker.DetectAlertsAsync(tenantId, _ct);
        await DriveAsync(api, driving, seq + 4, 4, i => (490 + (10 * i), 0));
        var resolved = await worker.DetectAlertsAsync(tenantId, _ct);
        var closed = Assert.Single(await AlertsAsync(driving.Shift.Id));

        Assert.Equal(new AlertDetectionSummary(1, 0, false), first);
        Assert.Equal(new AlertDetectionSummary(0, 0, false), again);
        Assert.Equal(0, parallel.Sum(summary => summary.Opened));
        Assert.Equal(("OffRoute", (string?)null, driving.Shift.Id), (opened.Type, opened.CloseReason, opened.ShiftId));
        Assert.Equal(driving.Shift.StartedAt, opened.StartedAt, TimeSpan.FromSeconds(1));
        Assert.InRange(opened.PeakOffRouteM ?? 0, 480, 520);
        Assert.Equal(0, tooSoon.Closed);
        Assert.Equal(1, resolved.Closed);
        Assert.Equal("Resolved", closed.CloseReason);
    }

    [Fact]
    public async Task TwoDetectorsAtOnce_OpenASingleAlert()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await DriveAsync(api, driving, 0, 25, i => (200 + (10 * i), 500));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        await using var otherWorker = database.CreateWorker(api.Clock, api.KeyPrefix);

        var summaries = await Task.WhenAll(
            worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct),
            otherWorker.DetectAlertsAsync(driving.Fleet.TenantId, _ct));

        Assert.Equal(1, summaries.Sum(summary => summary.Opened));
        Assert.Single(await AlertsAsync(driving.Shift.Id));
    }

    [Fact]
    public async Task EndingTheShift_ClosesItsOpenAlertsAsShiftEnded()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await DriveAsync(api, driving, 0, 25, i => (200 + (10 * i), 500));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        Assert.Equal(1, (await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct)).Opened);

        using var ended = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        var summary = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(0, 1, false), summary);
        Assert.Equal("ShiftEnded", Assert.Single(await AlertsAsync(driving.Shift.Id)).CloseReason);
    }

    [Fact]
    public async Task StoppedElevenMinutesMidRoute_OpensAStoppedAlert_AndMovingOnClosesIt()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var seq = await DriveAsync(api, driving, 0, 67, _ => (1000, 0));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        var stopped = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);
        var opened = Assert.Single(await AlertsAsync(driving.Shift.Id));
        await DriveAsync(api, driving, seq, 3, i => (1050 + (40 * i), 0));
        var moved = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(1, 0, false), stopped);
        Assert.Equal("Stopped", opened.Type);
        Assert.InRange(opened.StoppedProgressM ?? 0, 990, 1010);
        Assert.Equal(1, moved.Closed);
        Assert.Equal("Resolved", Assert.Single(await AlertsAsync(driving.Shift.Id)).CloseReason);
    }

    [Fact]
    public async Task StoppedAtTheEndOfTheRoute_DoesNotOpenAnAlert()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await DriveAsync(api, driving, 0, 67, _ => (100, 0));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        Assert.Equal(new AlertDetectionSummary(0, 0, false), await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct));
        Assert.Empty(await AlertsAsync(driving.Shift.Id));
    }

    [Fact]
    public async Task AShiftWithoutPositions_OpensNoSignalAfterTwoMinutes_AndAPositionClosesIt()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(TimeSpan.FromSeconds(110));
        var early = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(20));

        var silent = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);
        var opened = Assert.Single(await AlertsAsync(driving.Shift.Id));
        await DriveAsync(api, driving, 0, 1, _ => (500, 0));
        var back = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(0, 0, false), early);
        Assert.Equal(new AlertDetectionSummary(1, 0, false), silent);
        Assert.Equal("NoSignal", opened.Type);
        Assert.Equal(driving.Shift.StartedAt, opened.StartedAt, TimeSpan.FromSeconds(1));
        Assert.Equal(1, back.Closed);
        Assert.Equal("Resolved", Assert.Single(await AlertsAsync(driving.Shift.Id)).CloseReason);
    }

    [Fact]
    public async Task TheCentralThresholds_AreApplied()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await database.AdminScalarAsync<int>("""
            INSERT INTO alert_settings (id, tenant_id, off_route_enabled, off_route_m, off_route_minutes, stopped_enabled, stopped_minutes,
                terminal_radius_m, no_signal_enabled, no_signal_minutes, created_at, updated_at)
            VALUES (gen_random_uuid(), @id, true, 600, 3, true, 10, 300, false, 2, now(), now())
            RETURNING 1
            """, driving.Fleet.TenantId, _ct);
        await DriveAsync(api, driving, 0, 25, i => (200 + (10 * i), 500));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(new AlertDetectionSummary(0, 0, false), await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct));
    }

    [Fact]
    public async Task WhileTheHistoryIsBehind_OrRedisIsDown_NothingOpens()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        await using var withoutRedis = database.CreateWorker(
            api.Clock,
            api.KeyPrefix,
            new Dictionary<string, string?> { ["ConnectionStrings:Redis"] = WorkerTestKit.UnreachableRedis() });

        var noRedis = await withoutRedis.DetectAlertsAsync(driving.Fleet.TenantId, _ct);
        await api.Services.GetRequiredService<ILiveSignals>().ReportHistoryBehindAsync(TimeSpan.FromMinutes(5), _ct);
        var behind = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(0, 0, true), noRedis);
        Assert.Equal(new AlertDetectionSummary(0, 0, true), behind);
        Assert.Empty(await AlertsAsync(driving.Shift.Id));
    }

    [Fact]
    public async Task ThePeakRisesBetweenPasses_ButNotWithAnotherTrip_AndTheAlertResolvesOnTheNewTrip()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var tenantId = driving.Fleet.TenantId;
        var seq = await DriveAsync(api, driving, 0, 25, i => (200 + (10 * i), 500));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        Assert.Equal(1, (await worker.DetectAlertsAsync(tenantId, _ct)).Opened);
        var first = Assert.Single(await AlertsAsync(driving.Shift.Id)).PeakOffRouteM;

        seq = await DriveAsync(api, driving, seq, 6, i => (450 + (10 * i), 900));
        await worker.DetectAlertsAsync(tenantId, _ct);
        var raised = Assert.Single(await AlertsAsync(driving.Shift.Id)).PeakOffRouteM;
        using (var switched = await client.PostAsDriverAsync(
            $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        }

        seq = await DriveAsync(api, driving, seq, 4, i => (500 - (10 * i), 1600));
        var otherTrip = await worker.DetectAlertsAsync(tenantId, _ct);
        var afterSwitch = Assert.Single(await AlertsAsync(driving.Shift.Id));
        await DriveAsync(api, driving, seq, 8, i => (460 - (10 * i), 0));
        var resolved = await worker.DetectAlertsAsync(tenantId, _ct);

        Assert.InRange(first ?? 0, 480, 520);
        Assert.InRange(raised ?? 0, 880, 920);
        Assert.Equal(new AlertDetectionSummary(0, 0, false), otherTrip);
        Assert.Equal((raised, (string?)null), (afterSwitch.PeakOffRouteM, afterSwitch.CloseReason));
        Assert.Equal(1, resolved.Closed);
        Assert.Equal("Resolved", Assert.Single(await AlertsAsync(driving.Shift.Id)).CloseReason);
    }

    [Fact]
    public async Task AnActiveShiftWithoutAnOpenTrip_ResolvesItsOffRouteAlert()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await DriveAsync(api, driving, 0, 25, i => (200 + (10 * i), 500));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        Assert.Equal(1, (await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct)).Opened);
        await database.AdminScalarAsync<int>(
            "UPDATE trips SET ended_at = now() WHERE shift_id = @id AND ended_at IS NULL RETURNING 1", driving.Shift.Id, _ct);

        var summary = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(0, 1, false), summary);
        Assert.Equal("Resolved", Assert.Single(await AlertsAsync(driving.Shift.Id)).CloseReason);
    }

    [Fact]
    public async Task WithoutTheRedisSignal_TheHistoryFallbackCoversALongNoSignalThreshold_AndFindsTheRealStart()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await database.AdminScalarAsync<int>("""
            INSERT INTO alert_settings (id, tenant_id, off_route_enabled, off_route_m, off_route_minutes, stopped_enabled, stopped_minutes,
                terminal_radius_m, no_signal_enabled, no_signal_minutes, created_at, updated_at)
            VALUES (gen_random_uuid(), @id, true, 300, 3, true, 10, 300, true, 30, now(), now())
            RETURNING 1
            """, driving.Fleet.TenantId, _ct);
        var start = driving.Shift.StartedAt;
        var lastSignal = start.AddMinutes(15);
        await InsertPositionAsync(driving, lastSignal);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        MoveTo(api, start.AddMinutes(40));
        var quiet = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);
        MoveTo(api, start.AddMinutes(50));
        var silent = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(0, 0, false), quiet);
        Assert.Equal(new AlertDetectionSummary(1, 0, false), silent);
        var alert = Assert.Single(await AlertsAsync(driving.Shift.Id));
        Assert.Equal("NoSignal", alert.Type);
        Assert.Equal(lastSignal, alert.StartedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task AnOldRedisSignal_IsCorrectedByANewerPositionInTheHistory()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = driving.Shift.StartedAt;
        await DriveAsync(api, driving, 0, 1, _ => (500, 0));
        var lastSignal = start.AddSeconds(100);
        await InsertPositionAsync(driving, lastSignal);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        MoveTo(api, start.AddSeconds(170));
        var quiet = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);
        MoveTo(api, start.AddSeconds(230));
        var silent = await worker.DetectAlertsAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new AlertDetectionSummary(0, 0, false), quiet);
        Assert.Equal(new AlertDetectionSummary(1, 0, false), silent);
        Assert.Equal(lastSignal, Assert.Single(await AlertsAsync(driving.Shift.Id)).StartedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task TheStore_DoesNotOpenAnAlertForAShiftThatAlreadyEnded()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var ended = await api.StartDrivingAsync(client, _ct);
        var active = await api.StartDrivingAsync(client, _ct, fleet: ended.Fleet);
        using (var response = await client.PostAsDriverAsync($"/driver/shifts/{ended.Shift.Id}/end", ended.Token, null, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        var forEnded = await TryOpenAsync(worker, ended);
        var forActive = await TryOpenAsync(worker, active);

        Assert.Equal((false, true), (forEnded, forActive));
        Assert.Empty(await AlertsAsync(ended.Shift.Id));
        Assert.Single(await AlertsAsync(active.Shift.Id));
    }

    private Task<bool> TryOpenAsync(IServiceProvider worker, OnShift driving) =>
        worker.InTenantAsync(driving.Fleet.TenantId, services => services.GetRequiredService<IAlertStore>().TryOpenAsync(
            Alert.Open(
                new AlertOpening(AlertType.NoSignal, driving.Fleet.LineId, driving.BusId, driving.Driver.Id, driving.Shift.Id, null, null, driving.Shift.StartedAt),
                driving.Shift.StartedAt.AddMinutes(3)),
            _ct));

    private static void MoveTo(IdentityApiFactory api, DateTimeOffset at) => api.Clock.Advance(at - api.Clock.Now);

    private async Task InsertPositionAsync(OnShift driving, DateTimeOffset at)
    {
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO positions (tenant_id, bus_id, shift_id, trip_id, recorded_at, received_at, geom, speed_kmh, heading, accuracy_m, progress_m, off_route_m)
            VALUES (@tenant, @bus, @shift, @trip, @at, @at, ST_SetSRID(ST_MakePoint(@lng, @lat), 4326), 20, 0, 5, 500, 0)
            """);
        command.Parameters.AddWithValue("tenant", driving.Fleet.TenantId);
        command.Parameters.AddWithValue("bus", driving.BusId);
        command.Parameters.AddWithValue("shift", driving.Shift.Id);
        command.Parameters.AddWithValue("trip", driving.Shift.CurrentTrip!.Id);
        command.Parameters.AddWithValue("at", at);
        command.Parameters.AddWithValue("lng", RouteLongitude);
        command.Parameters.AddWithValue("lat", RouteLatitude + (500 / RouteTestData.MetersPerDegreeLatitude));
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task<long> DriveAsync(IdentityApiFactory api, OnShift driving, long seq, int count, Func<int, (double NorthM, double EastM)> at)
    {
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, count)
            .Select(i =>
            {
                var (north, east) = at(i);
                return OnRoute(seq + i + 1, start.AddTicks(Interval.Ticks * i), northM: north, eastM: east);
            })
            .ToArray();
        api.Clock.Advance((Interval * count) + TimeSpan.FromSeconds(1));
        var before = await database.CountPositionsAsync("shift_id = @id", driving.Shift.Id, _ct);
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        Assert.Equal(before + count, await database.WaitForPositionsAsync("shift_id = @id", driving.Shift.Id, before + count, _ct));
        return seq + count;
    }

    private Task<List<AlertRow>> AlertsAsync(Guid shiftId) =>
        database.AdminListAsync(
            "SELECT type, close_reason, shift_id, started_at, peak_off_route_m, stopped_progress_m FROM alerts WHERE shift_id = @id ORDER BY opened_at",
            shiftId,
            reader => new AlertRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetGuid(2),
                reader.GetFieldValue<DateTimeOffset>(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5)),
            _ct);

    private sealed record AlertRow(string Type, string? CloseReason, Guid ShiftId, DateTimeOffset StartedAt, int? PeakOffRouteM, int? StoppedProgressM);
}
