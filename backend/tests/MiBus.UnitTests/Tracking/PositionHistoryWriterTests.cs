using System.Diagnostics.Metrics;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.Infrastructure.Tracking.History;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class PositionHistoryWriterTests
{
    private static readonly Guid TripId = Guid.Parse("00000000-0000-0000-0000-0000000a0001");

    private static ProcessedBatch BatchOf(params ProcessedPosition[] positions) =>
        new(Bus1, PositionTransport.Hub, Guid.NewGuid(), Now, ShiftActive: true, positions);

    private static ProcessedPosition Accepted(long seq, double? progressM = 1234.5, double? offRouteM = 12.4, double? heading = 270) =>
        new(Position(seq, Now.AddSeconds(-seq), heading: heading), PositionOutcome.Accepted, Broadcast: false, 0, Direction.Outbound, progressM, offRouteM, TripId);

    [Fact]
    public void From_KeepsOnlyAcceptedPositionsWithATrip_AndRoundsTheMeters()
    {
        var withoutTrip = Accepted(2) with { TripId = null };
        var duplicate = Accepted(3) with { Outcome = PositionOutcome.Duplicate };
        var rejected = Accepted(4) with { Outcome = PositionOutcome.RejectedLowAccuracy };

        var rows = PositionRow.From(BatchOf(Accepted(1), withoutTrip, duplicate, rejected));

        var row = Assert.Single(rows);
        Assert.Equal((TenantId, BusId, Shift1.ShiftId, TripId), (row.TenantId, row.BusId, row.ShiftId, row.TripId));
        Assert.Equal((Now.AddSeconds(-1), Now), (row.RecordedAt, row.ReceivedAt));
        Assert.Equal((-17.3935, -66.1570), (row.Lat, row.Lng));
        Assert.Equal(((float?)23.4f, (float?)270f, 8.5f), (row.SpeedKmh, row.Heading, row.AccuracyM));
        Assert.Equal(((int?)1235, (int?)12), (row.ProgressM, row.OffRouteM));
    }

    [Fact]
    public void From_WithoutProjectionOrWithAlmost360Heading_StoresNullsAndZero()
    {
        var rows = PositionRow.From(BatchOf(Accepted(1, progressM: null, offRouteM: null, heading: 359.99999999)));

        var row = Assert.Single(rows);
        Assert.Null(row.ProgressM);
        Assert.Null(row.OffRouteM);
        Assert.Equal(0f, row.Heading);
    }

    [Fact]
    public void OnBatchProcessed_WhenTheChannelIsFull_DropsTheOldestAndCountsThem()
    {
        long dropped = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == TrackingMetrics.MeterName && instrument.Name == "mibus.positions.dropped")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref dropped, value));
        listener.Start();
        var writer = new PositionHistoryWriter(
            new NeverStore(),
            new PositionHistoryOptions { ChannelCapacity = 3 },
            new ManualTimeProvider(Now),
            NullLogger<PositionHistoryWriter>.Instance);

        writer.OnBatchProcessed(BatchOf(Accepted(1), Accepted(2), Accepted(3), Accepted(4), Accepted(5)));

        Assert.Equal(3, writer.Queued);
        Assert.Equal(2, Interlocked.Read(ref dropped));
        Assert.True(writer.IsDegraded(Now));
    }

    [Fact]
    public void IsDegraded_WhenTheBacklogPassesEightyPercent()
    {
        var writer = new PositionHistoryWriter(
            new NeverStore(),
            new PositionHistoryOptions { ChannelCapacity = 10 },
            new ManualTimeProvider(Now),
            NullLogger<PositionHistoryWriter>.Instance);

        writer.OnBatchProcessed(BatchOf([.. Enumerable.Range(1, 8).Select(seq => Accepted(seq))]));
        var atEighty = writer.IsDegraded(Now);
        writer.OnBatchProcessed(BatchOf(Accepted(9)));

        Assert.False(atEighty);
        Assert.True(writer.IsDegraded(Now));
    }

    [Fact]
    public async Task AFlushFailingWithANonTransientError_AfterThreeAttempts_GoesRowByRow()
    {
        var store = new FailingStore("42501");
        var writer = FastWriter(store);
        writer.OnBatchProcessed(BatchOf(Accepted(1), Accepted(2)));

        await writer.StartAsync(TestContext.Current.CancellationToken);
        await store.RowByRow.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await writer.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, store.BulkAttempts);
        Assert.Null(writer.FailingSince);
    }

    [Fact]
    public async Task AFlushFailingWithATransientError_KeepsRetryingInBulk()
    {
        var store = new FailingStore("40001");
        var writer = FastWriter(store);
        writer.OnBatchProcessed(BatchOf(Accepted(1)));

        await writer.StartAsync(TestContext.Current.CancellationToken);
        await store.Attempted(6).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await writer.StopAsync(TestContext.Current.CancellationToken);

        Assert.False(store.RowByRow.Task.IsCompleted);
        Assert.NotNull(writer.FailingSince);
    }

    [Theory]
    [InlineData("40001", true)]
    [InlineData("40P01", true)]
    [InlineData("55P03", true)]
    [InlineData("08006", true)]
    [InlineData("53300", true)]
    [InlineData("57P01", true)]
    [InlineData("42501", false)]
    [InlineData("23505", false)]
    [InlineData("22003", false)]
    [InlineData("57014", false)]
    public void IsTransient_OnlyForConnectionConcurrencyAndResourceErrors(string sqlState, bool transient) =>
        Assert.Equal(transient, PositionWriteErrors.IsTransient(Error(sqlState)));

    [Fact]
    public async Task TheStatusPublisher_ReportsTheHistoryBehindOnlyWhileTheWriterFails()
    {
        var signals = new RecordingSignals();
        var clock = new ManualTimeProvider(Now);
        var idle = new PositionHistoryWriter(new NeverStore(), new PositionHistoryOptions { ChannelCapacity = 10 }, clock, NullLogger<PositionHistoryWriter>.Instance);
        var backlog = new PositionHistoryWriter(new NeverStore(), new PositionHistoryOptions { ChannelCapacity = 2 }, clock, NullLogger<PositionHistoryWriter>.Instance);
        backlog.OnBatchProcessed(BatchOf(Accepted(1), Accepted(2)));

        await new PositionHistoryStatusPublisher(idle, signals, clock).PublishOnceAsync(TestContext.Current.CancellationToken);
        var afterIdle = signals.HistoryBehind;
        await new PositionHistoryStatusPublisher(backlog, signals, clock).PublishOnceAsync(TestContext.Current.CancellationToken);

        Assert.False(afterIdle);
        Assert.True(signals.HistoryBehind);
        Assert.False(PositionHistoryStatusPublisher.IsBehind(idle, Now));
        Assert.True(PositionHistoryStatusPublisher.IsBehind(backlog, Now));
    }

    private static PositionHistoryWriter FastWriter(IPositionRowStore store) =>
        new(
            store,
            new PositionHistoryOptions
            {
                FlushInterval = TimeSpan.FromMilliseconds(1),
                MinRetryDelay = TimeSpan.FromMilliseconds(1),
                MaxRetryDelay = TimeSpan.FromMilliseconds(5),
            },
            TimeProvider.System,
            NullLogger<PositionHistoryWriter>.Instance);

    private static PostgresException Error(string sqlState) => new("falla de prueba", "ERROR", "ERROR", sqlState);

    private sealed class FailingStore(string sqlState) : IPositionRowStore
    {
        private readonly TaskCompletionSource _attempts = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _bulkAttempts;
        private int _awaitedAttempts = int.MaxValue;

        public TaskCompletionSource RowByRow { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int BulkAttempts => Volatile.Read(ref _bulkAttempts);

        public Task Attempted(int count)
        {
            Volatile.Write(ref _awaitedAttempts, count);
            if (BulkAttempts >= count)
            {
                _attempts.TrySetResult();
            }

            return _attempts.Task;
        }

        public Task<int> InsertAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _bulkAttempts) >= Volatile.Read(ref _awaitedAttempts))
            {
                _attempts.TrySetResult();
            }

            throw Error(sqlState);
        }

        public Task<RowByRowResult> InsertEachAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken)
        {
            RowByRow.TrySetResult();
            return Task.FromResult(new RowByRowResult(0, rows.Count, Error(sqlState)));
        }
    }

    private sealed class NeverStore : IPositionRowStore
    {
        public Task<int> InsertAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No se usa en estas pruebas.");

        public Task<RowByRowResult> InsertEachAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No se usa en estas pruebas.");
    }
}
