using System.Globalization;
using System.Net;
using System.Text.Json;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using MiBus.Infrastructure.Tracking.History;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Worker;

public sealed class TripMetricsTests(PostgresFixture database)
{
    private static readonly TimeSpan SettleDelay = TripMetricsOptions.MinSettleDelay + TimeSpan.FromMinutes(1);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ATripAlongThreeQuartersOfTheRoute_MeasuresItsLength_IsIncomplete_AndCrossesTheMidpoint()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, 31).Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 50 * i)).ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(160));
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 31, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        var pending = (await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct)).Measured;
        api.Clock.Advance(SettleDelay);
        var measured = (await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct)).Measured;
        var again = (await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct)).Measured;

        var routeLength = await database.AdminScalarAsync<int>("SELECT length_m FROM routes WHERE id = @id", driving.Fleet.OutboundRouteId, _ct);
        var expected = routeLength * 1500 / 2000.0;
        var distance = await database.AdminScalarAsync<int>("SELECT distance_m FROM trips WHERE shift_id = @id", driving.Shift.Id, _ct);
        using var historyResponse = await client.GetWithAsync("/driver/shifts?period=Today", _ct, bearer: api.TokenFor(driving.Driver));
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync(_ct));
        var item = history.RootElement.GetProperty("shifts").GetProperty("items")[0];

        var metrics = await ReadMetricsAsync(driving.Shift.Id);

        Assert.Equal((0, 1, 0), (pending, measured, again));
        Assert.InRange(distance, expected * 0.98, expected * 1.02);
        Assert.Equal(Math.Round(distance / 1000.0, 1), item.GetProperty("distanceKm").GetDouble());
        Assert.InRange(metrics.CoveredM, expected * 0.98, expected * 1.02);
        Assert.False(metrics.Completed);
        Assert.Contains(Math.Round((metrics.MidCrossedAt!.Value - start).TotalSeconds), new[] { 100.0, 105.0 });
        Assert.InRange(metrics.MeasuredAt, api.Clock.Now.AddMilliseconds(-1), api.Clock.Now);
    }

    [Fact]
    public async Task ATripAlongNinetyPercentOfTheRoute_IsComplete()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, 37).Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 50 * i)).ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(190));
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 37, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        var routeLength = await database.AdminScalarAsync<int>("SELECT length_m FROM routes WHERE id = @id", driving.Fleet.OutboundRouteId, _ct);
        var metrics = await ReadMetricsAsync(driving.Shift.Id);
        Assert.InRange(metrics.CoveredM, routeLength * 0.88, routeLength * 0.92);
        Assert.True(metrics.Completed);
    }

    [Fact]
    public async Task PositionsFarFromTheRoute_DoNotCountAsCovered_NorAsCrossingTheMidpoint()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, 37)
            .Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 50 * i, eastM: i <= 6 ? 0 : 500))
            .ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(190));
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 37, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(
            api.Clock,
            api.KeyPrefix,
            new Dictionary<string, string?> { ["Worker:TripDistance:CompletionRatio"] = "0.5" });
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        var routeLength = await database.AdminScalarAsync<int>("SELECT length_m FROM routes WHERE id = @id", driving.Fleet.OutboundRouteId, _ct);
        var metrics = await ReadMetricsAsync(driving.Shift.Id);
        Assert.InRange(metrics.CoveredM, routeLength * 0.14, routeLength * 0.16);
        Assert.False(metrics.Completed);
        Assert.Null(metrics.MidCrossedAt);
    }

    [Fact]
    public async Task ABusStoppedForTenMinutesWithGpsNoise_MeasuresLessThan50Meters()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var random = new Random(42);
        var positions = Enumerable.Range(0, 120)
            .Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 500 + Noise(random), eastM: Noise(random)))
            .ToArray();
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 120, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        var distance = await database.AdminScalarAsync<int>("SELECT distance_m FROM trips WHERE shift_id = @id", driving.Shift.Id, _ct);
        Assert.InRange(distance, 0, 49);
    }

    [Fact]
    public async Task ATripWithoutPositions_MeasuresZero()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        Assert.Equal(0, await database.AdminScalarAsync<int>("SELECT distance_m FROM trips WHERE shift_id = @id", driving.Shift.Id, _ct));
        var metrics = await ReadMetricsAsync(driving.Shift.Id);
        Assert.Equal((0, false, (DateTimeOffset?)null), (metrics.CoveredM, metrics.Completed, metrics.MidCrossedAt));
    }

    [Fact]
    public async Task ATripThatStartsPastTheMidpoint_DoesNotCrossIt()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, 13).Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 1200 + (50 * i))).ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(70));
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 13, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        var metrics = await ReadMetricsAsync(driving.Shift.Id);
        Assert.InRange(metrics.CoveredM, 550, 650);
        Assert.Null(metrics.MidCrossedAt);
    }

    [Fact]
    public async Task ATripMeasuredBeforeTheMetrics_IsMeasuredAgain_AndKeepsItsDistanceWithoutPositions()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var withPositions = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, 37).Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 50 * i)).ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(190));
        await api.SendAsync(withPositions.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", withPositions.BusId, 37, _ct);
        await EndAsync(api, client, withPositions);
        var withoutPositions = await api.StartDrivingAsync(client, _ct, fleet: withPositions.Fleet);
        await EndAsync(api, client, withoutPositions);
        await database.AdminExecuteAsync("UPDATE trips SET distance_m = 9999 WHERE shift_id = @id", withPositions.Shift.Id, _ct);
        await database.AdminExecuteAsync("UPDATE trips SET distance_m = 1234 WHERE shift_id = @id", withoutPositions.Shift.Id, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(2, false), await worker.MeasureTripsAsync(withPositions.Fleet.TenantId, _ct));

        var measured = await ReadMetricsAsync(withPositions.Shift.Id);
        var distance = await database.AdminScalarAsync<int>("SELECT distance_m FROM trips WHERE shift_id = @id", withPositions.Shift.Id, _ct);
        Assert.InRange(distance, 1700, 1900);
        Assert.True(measured.Completed);
        Assert.Equal(
            "1234|||true",
            await database.AdminScalarAsync<string>(
                "SELECT distance_m || '|' || coalesce(covered_m::text, '') || '|' || coalesce(completed::text, '') || '|' || (measured_at IS NOT NULL) " +
                "FROM trips WHERE shift_id = @id",
                withoutPositions.Shift.Id,
                _ct));
    }

    [Fact]
    public async Task TheMostRecentTrips_AreMeasuredFirst()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(4));
        using (var switched = await client.PostAsDriverAsync(
            $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromMinutes(4));
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(
            api.Clock,
            api.KeyPrefix,
            new Dictionary<string, string?> { ["Worker:TripDistance:BatchSize"] = "1" });
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        Assert.Equal(
            "1:false,2:true",
            await database.AdminScalarAsync<string>(
                "SELECT string_agg(sequence || ':' || (measured_at IS NOT NULL), ',' ORDER BY sequence) FROM trips WHERE shift_id = @id",
                driving.Shift.Id,
                _ct));
    }

    [Fact]
    public async Task WhileTheHistoryWriterIsBehind_TheMeasurementIsSkipped()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await EndAsync(api, client, driving);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        await api.Services.GetRequiredService<ILiveSignals>().ReportHistoryBehindAsync(TimeSpan.FromMinutes(5), _ct);
        api.Clock.Advance(SettleDelay);

        Assert.Equal(new TripMetricsSummary(0, true), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        Assert.Equal(0, await database.AdminScalarAsync<long>("SELECT count(*) FROM trips WHERE shift_id = @id AND measured_at IS NOT NULL", driving.Shift.Id, _ct));
    }

    [Fact]
    public async Task TheTripMetricsQuery_UnderRls_UsesTheTripIndexAndPrunesPartitions()
    {
        var tenant = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var nextMonths = Enumerable.Range(1, 2)
            .Select(i => "positions_p" + new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(i).ToString("yyyy_MM", CultureInfo.InvariantCulture))
            .ToList();
        var sql = PositionHistoryQueries.TripMetricsSql
            .Replace("@tolerance", "10", StringComparison.Ordinal)
            .Replace("@on_route_max_m", "300", StringComparison.Ordinal)
            .Replace("@midpoint_m", "1000", StringComparison.Ordinal)
            .Replace("@trip_id", $"'{Guid.NewGuid()}'::uuid", StringComparison.Ordinal)
            .Replace("@from", $"'{now.AddMinutes(-30):O}'::timestamptz", StringComparison.Ordinal)
            .Replace("@to", $"'{now:O}'::timestamptz", StringComparison.Ordinal);
        await database.AnalyzeAsync(_ct, "positions");
        await using var connection = await database.OpenAppConnectionAsync(tenant, _ct);
        await using var explain = new NpgsqlCommand(sql, connection);

        var text = await QueryPlans.ExplainAsync(explain, _ct, QueryPlans.NoSeqScan);
        Assert.Contains("trip_id_recorded_at_idx", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan", text, StringComparison.Ordinal);
        Assert.All(nextMonths, partition => Assert.DoesNotContain(partition, text, StringComparison.Ordinal));
    }

    private async Task EndAsync(IdentityApiFactory api, HttpClient client, OnShift driving)
    {
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        using var response = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<TripMetricsRow> ReadMetricsAsync(Guid shiftId) =>
        Assert.Single(await database.AdminListAsync(
            "SELECT covered_m, completed, mid_crossed_at, measured_at FROM trips WHERE shift_id = @id",
            shiftId,
            reader => new TripMetricsRow(
                reader.GetInt32(0),
                reader.GetBoolean(1),
                reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2),
                reader.GetFieldValue<DateTimeOffset>(3)),
            _ct));

    private static double Noise(Random random) => (random.NextDouble() * 10) - 5;

    private sealed record TripMetricsRow(int CoveredM, bool Completed, DateTimeOffset? MidCrossedAt, DateTimeOffset MeasuredAt);
}
