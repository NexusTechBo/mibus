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

public sealed class TripDistanceTests(PostgresFixture database)
{
    private static readonly TimeSpan SettleDelay = TripDistanceOptions.MinSettleDelay + TimeSpan.FromMinutes(1);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ATripAlongTheRoute_MeasuresTheTraveledLength_AndTheDriverHistoryShowsIt()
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

        Assert.Equal((0, 1, 0), (pending, measured, again));
        Assert.InRange(distance, expected * 0.98, expected * 1.02);
        Assert.Equal(Math.Round(distance / 1000.0, 1), item.GetProperty("distanceKm").GetDouble());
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

        Assert.Equal(new TripDistanceSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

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

        Assert.Equal(new TripDistanceSummary(1, false), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        Assert.Equal(0, await database.AdminScalarAsync<int>("SELECT distance_m FROM trips WHERE shift_id = @id", driving.Shift.Id, _ct));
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

        Assert.Equal(new TripDistanceSummary(0, true), await worker.MeasureTripsAsync(driving.Fleet.TenantId, _ct));

        Assert.Equal(0, await database.AdminScalarAsync<long>("SELECT count(*) FROM trips WHERE shift_id = @id AND distance_m IS NOT NULL", driving.Shift.Id, _ct));
    }

    [Fact]
    public async Task TheTripLengthQuery_UnderRls_UsesTheTripIndexAndPrunesPartitions()
    {
        var tenant = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var nextMonths = Enumerable.Range(1, 2)
            .Select(i => "positions_p" + new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(i).ToString("yyyy_MM", CultureInfo.InvariantCulture))
            .ToList();
        var sql = PositionHistoryQueries.TripLengthSql
            .Replace("@tolerance", "10", StringComparison.Ordinal)
            .Replace("@trip_id", $"'{Guid.NewGuid()}'::uuid", StringComparison.Ordinal)
            .Replace("@from", $"'{now.AddMinutes(-30):O}'::timestamptz", StringComparison.Ordinal)
            .Replace("@to", $"'{now:O}'::timestamptz", StringComparison.Ordinal);
        await using var connection = await database.OpenAppConnectionAsync(tenant, _ct);
        await using (var noSeqScan = new NpgsqlCommand("SET enable_seqscan = off", connection))
        {
            await noSeqScan.ExecuteNonQueryAsync(_ct);
        }

        await using var explain = new NpgsqlCommand("EXPLAIN (COSTS OFF) " + sql, connection);
        var plan = new List<string>();
        await using (var reader = await explain.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                plan.Add(reader.GetString(0));
            }
        }

        var text = string.Join('\n', plan);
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

    private static double Noise(Random random) => (random.NextDouble() * 10) - 5;
}
