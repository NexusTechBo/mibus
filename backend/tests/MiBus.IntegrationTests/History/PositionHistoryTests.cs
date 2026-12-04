using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.Infrastructure.Tracking.History;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using MiBus.IntegrationTests.Worker;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.History;

public sealed class PositionHistoryTests(PostgresFixture database)
{
    private const string BusRowsSql = """
        SELECT recorded_at, trip_id, shift_id, tenant_id, progress_m, off_route_m, accuracy_m, ST_Y(geom), ST_SRID(geom)
        FROM positions WHERE bus_id = @id ORDER BY recorded_at
        """;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task AcceptedPositions_AreStoredOnceWithTripProgressAndDistanceToTheRoute()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var now = api.Clock.Now;
        PositionDto[] positions =
        [
            OnRoute(1, now.AddSeconds(-20), northM: 100),
            OnRoute(2, now.AddSeconds(-15), northM: 150, eastM: 40),
            OnRoute(3, now.AddSeconds(-10), northM: 200),
            Position(4, now.AddSeconds(-5), accuracyM: 99),
        ];

        var first = await api.SendAsync(driving.Token, Batch(positions), _ct);
        var stored = await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 3, _ct);
        var again = await api.SendAsync(driving.Token, Batch(positions), _ct);
        await Task.Delay(TimeSpan.FromSeconds(2.5), _ct);
        var rows = await database.AdminListAsync(
            BusRowsSql,
            driving.BusId,
            reader => new
            {
                RecordedAt = reader.GetFieldValue<DateTimeOffset>(0),
                TripId = reader.GetGuid(1),
                ShiftId = reader.GetGuid(2),
                TenantId = reader.GetGuid(3),
                ProgressM = reader.GetInt32(4),
                OffRouteM = reader.GetInt32(5),
                AccuracyM = reader.GetFloat(6),
                Lat = reader.GetDouble(7),
                Srid = reader.GetInt32(8),
            },
            _ct);

        Assert.Equal((3, 1), (first.Accepted, first.Rejected));
        Assert.Equal(3, again.Accepted);
        Assert.Equal(3L, stored);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal(
            (driving.Shift.CurrentTrip!.Id, driving.Shift.Id, driving.Fleet.TenantId, 5f, 4326),
            (row.TripId, row.ShiftId, row.TenantId, row.AccuracyM, row.Srid)));
        Assert.Equal(positions[..3].Select(p => p.RecordedAt.ToUnixTimeMilliseconds()), rows.Select(r => r.RecordedAt.ToUnixTimeMilliseconds()));
        Assert.Equal(positions[0].Lat, rows[0].Lat, 6);
        Assert.InRange(rows[0].ProgressM, 95, 105);
        Assert.InRange(rows[1].ProgressM, 145, 155);
        Assert.InRange(rows[2].ProgressM, 195, 205);
        Assert.InRange(rows[0].OffRouteM, 0, 2);
        Assert.InRange(rows[1].OffRouteM, 38, 42);
    }

    [Fact]
    public async Task PositionsOfAShiftClosedLessThan30MinutesAgo_AreStoredWithProgress()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var queuedAt = api.Clock.Now.AddSeconds(5);
        api.Clock.Advance(TimeSpan.FromSeconds(10));
        using (var end = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromMinutes(5));

        var result = await api.SendAsync(driving.Token, Batch(OnRoute(1, queuedAt, northM: 300)), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 1, _ct);
        var progress = await database.AdminScalarAsync<int>("SELECT progress_m FROM positions WHERE bus_id = @id", driving.BusId, _ct);

        Assert.Equal(1, result.Accepted);
        Assert.Null(result.Neighbors);
        Assert.InRange(progress, 295, 305);
    }

    [Fact]
    public async Task Writer_StoresTwoTenantsInOneFlush_AndDiscardsOnlyTheRowWithoutPartition()
    {
        long rejected = 0;
        using var listener = Listen("mibus.positions.rejected", value => Interlocked.Add(ref rejected, value));
        var (tenantA, busA) = (Guid.NewGuid(), Guid.NewGuid());
        var (tenantB, busB) = (Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        await using var services = CreateWriterServices();
        var writer = services.GetRequiredService<PositionHistoryWriter>();
        writer.OnBatchProcessed(Processed(tenantA, busA, now.AddSeconds(-3), now.AddSeconds(-2)));
        writer.OnBatchProcessed(Processed(tenantB, busB, new DateTimeOffset(2019, 1, 1, 0, 0, 0, TimeSpan.Zero), now.AddSeconds(-1)));

        await writer.StartAsync(_ct);
        var storedA = await database.WaitForPositionsAsync("bus_id = @id", busA, 2, _ct);
        var storedB = await database.WaitForPositionsAsync("bus_id = @id", busB, 1, _ct);
        await writer.StopAsync(_ct);

        Assert.Equal((2L, 1L), (storedA, storedB));
        Assert.Equal(1L, await database.CountPositionsAsync("tenant_id = @id", tenantB, _ct));
        Assert.True(Interlocked.Read(ref rejected) >= 1);
        Assert.Null(writer.FailingSince);
    }

    [Fact]
    public async Task Writer_WhenTheDatabaseFails_RetriesWithoutLosingRows()
    {
        var (tenant, bus) = (Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        FlakyStore? flaky = null;
        await using var services = CreateWriterServices(
            new Dictionary<string, string?> { ["Tracking:History:MinRetryDelay"] = "00:00:00.200" },
            services => services.AddSingleton<IPositionRowStore>(provider => flaky = new FlakyStore(new NpgsqlPositionRowStore(provider), failures: 3)));
        var writer = services.GetRequiredService<PositionHistoryWriter>();
        writer.OnBatchProcessed(Processed(tenant, bus, now.AddSeconds(-3), now.AddSeconds(-2), now.AddSeconds(-1)));

        await writer.StartAsync(_ct);
        var failingSince = await EventuallyAsync(() => Task.FromResult(writer.FailingSince), since => since is not null, _ct, seconds: 10);
        var stored = await database.WaitForPositionsAsync("bus_id = @id", bus, 3, _ct);
        await writer.StopAsync(_ct);

        Assert.NotNull(failingSince);
        Assert.Equal(3L, stored);
        Assert.Equal(4, flaky!.Calls);
        Assert.Null(writer.FailingSince);
        Assert.Equal(0L, writer.Pending);
    }

    [Fact]
    public async Task Writer_OnShutdown_DrainsTheChannel()
    {
        var (tenant, bus) = (Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        await using var services = CreateWriterServices(new Dictionary<string, string?> { ["Tracking:History:FlushInterval"] = "01:00:00" });
        var writer = services.GetRequiredService<PositionHistoryWriter>();
        await writer.StartAsync(_ct);
        writer.OnBatchProcessed(Processed(tenant, bus, now.AddSeconds(-5), now.AddSeconds(-4), now.AddSeconds(-3), now.AddSeconds(-2)));
        await Task.Delay(300, _ct);
        var beforeStop = await database.CountPositionsAsync("bus_id = @id", bus, _ct);

        await writer.StopAsync(_ct);

        Assert.Equal(0L, beforeStop);
        Assert.Equal(4L, await database.CountPositionsAsync("bus_id = @id", bus, _ct));
    }

    [Fact]
    public async Task Readiness_WithTheHistoryBacklogOverEightyPercent_ReportsPositionsWriterDegraded()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["Tracking:History:ChannelCapacity"] = "10",
            ["Tracking:History:FlushInterval"] = "01:00:00",
        });
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        using var healthy = JsonDocument.Parse(await client.GetStringAsync("/health/ready", _ct));
        var now = api.Clock.Now;

        await api.SendAsync(
            driving.Token,
            Batch([.. Enumerable.Range(1, 9).Select(i => OnRoute(i, now.AddSeconds(-20 + i), northM: 100 + (i * 10)))]),
            _ct);
        using var response = await client.GetAsync("/health/ready", _ct);
        using var degraded = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal("Healthy", healthy.RootElement.GetProperty("checks").GetProperty("positions-writer").GetString());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Degraded", degraded.RootElement.GetProperty("checks").GetProperty("positions-writer").GetString());
        Assert.Equal("Degraded", degraded.RootElement.GetProperty("status").GetString());
    }

    private ServiceProvider CreateWriterServices(
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? configure = null) =>
        database.CreateServices(configure: services =>
        {
            services.AddLogging();
            services.AddPositionHistoryWriter();
            services.Configure<PositionHistoryOptions>(options =>
            {
                foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                {
                    switch (key)
                    {
                        case "Tracking:History:MinRetryDelay":
                            options.MinRetryDelay = TimeSpan.Parse(value!, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                        case "Tracking:History:FlushInterval":
                            options.FlushInterval = TimeSpan.Parse(value!, System.Globalization.CultureInfo.InvariantCulture);
                            break;
                    }
                }
            });
            configure?.Invoke(services);
        });

    private static ProcessedBatch Processed(Guid tenantId, Guid busId, params DateTimeOffset[] recordedAt)
    {
        var sender = new PositionSender(tenantId, Guid.NewGuid(), Guid.NewGuid(), busId, Guid.NewGuid());
        var tripId = Guid.NewGuid();
        return new ProcessedBatch(
            sender,
            PositionTransport.Hub,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            ShiftActive: true,
            [.. recordedAt.Select((at, i) => new ProcessedPosition(
                Position(i + 1, at),
                PositionOutcome.Accepted,
                Broadcast: false,
                0,
                Direction.Outbound,
                100 + i,
                3,
                tripId))]);
    }

    private static MeterListener Listen(string instrumentName, Action<long> onMeasurement)
    {
        var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == TrackingMetrics.MeterName && instrument.Name == instrumentName)
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => onMeasurement(value));
        listener.Start();
        return listener;
    }

    private sealed class FlakyStore(IPositionRowStore inner, int failures) : IPositionRowStore
    {
        private int _calls;

        public int Calls => _calls;

        public Task<int> InsertAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken) =>
            Interlocked.Increment(ref _calls) <= failures
                ? throw new NpgsqlException("Conexión con la base perdida (simulada).")
                : inner.InsertAsync(rows, cancellationToken);

        public Task<RowByRowResult> InsertEachAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken) =>
            inner.InsertEachAsync(rows, cancellationToken);
    }
}
