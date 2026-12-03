using MiBus.Application.Tracking;
using MiBus.Infrastructure.Tracking.Poc;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class InMemoryPocStatsTests
{
    private readonly ManualTimeProvider _time = new(Now);

    private static ProcessedBatch Processed(
        PositionTransport transport,
        DateTimeOffset receivedAt,
        params (long Seq, DateTimeOffset RecordedAt, PositionOutcome Outcome, bool Broadcast)[] positions) =>
        new(
            Bus1,
            transport,
            Guid.NewGuid(),
            receivedAt,
            true,
            [.. positions.Select(p => new ProcessedPosition(Position(p.Seq, p.RecordedAt), p.Outcome, p.Broadcast))]);

    [Fact]
    public void Snapshot_CountsOutcomesPerDevice()
    {
        var stats = new InMemoryPocStats(_time);
        stats.OnBatchProcessed(Processed(
            PositionTransport.Hub,
            Now,
            (1, Now.AddSeconds(-3), PositionOutcome.Accepted, true),
            (1, Now.AddSeconds(-3), PositionOutcome.Duplicate, false),
            (2, Now.AddSeconds(90), PositionOutcome.RejectedFutureTimestamp, false),
            (3, Now, PositionOutcome.RejectedInvalidCoordinates, false),
            (4, Now, PositionOutcome.RejectedLowAccuracy, false),
            (6, Now.AddHours(-9), PositionOutcome.RejectedOutsideShift, false)));
        stats.OnBatchProcessed(Processed(PositionTransport.Hub, Now, (5, Now.AddSeconds(-1), PositionOutcome.Accepted, true)));

        var device = Assert.Single(stats.GetSnapshot().Devices);

        Assert.Equal(Bus1.BusId, device.BusId);
        Assert.Equal(PositionTransport.Hub, device.Transport);
        Assert.Equal(2, device.Batches);
        Assert.Equal(7, device.Received);
        Assert.Equal(2, device.Accepted);
        Assert.Equal(1, device.Duplicates);
        Assert.Equal(4, device.Rejected);
        Assert.Equal(1, device.RejectedOutsideShift);
        Assert.Equal((Driver1.DriverId, Shift1.ShiftId, true), (device.DriverId, device.ShiftId, device.ShiftActive));
        Assert.Equal(1, device.RejectedFutureTimestamp);
        Assert.Equal(1, device.RejectedInvalidCoordinates);
        Assert.Equal(1, device.RejectedLowAccuracy);
        Assert.Equal(2, device.Broadcast);
    }

    [Fact]
    public void Snapshot_CountsGapsOverThresholdBetweenSortedAcceptedPositions()
    {
        var stats = new InMemoryPocStats(_time);
        var t0 = Now.AddMinutes(-10);
        stats.OnBatchProcessed(Processed(
            PositionTransport.Hub,
            Now,
            (1, t0, PositionOutcome.Accepted, false),
            (2, t0.AddSeconds(5), PositionOutcome.Accepted, false),
            (3, t0.AddSeconds(40), PositionOutcome.Accepted, false),
            (4, t0.AddSeconds(60), PositionOutcome.Accepted, true),
            (5, t0.AddSeconds(100), PositionOutcome.RejectedLowAccuracy, false)));
        stats.OnBatchProcessed(Processed(PositionTransport.Hub, Now, (6, t0.AddSeconds(50), PositionOutcome.Accepted, false)));

        var device = Assert.Single(stats.GetSnapshot().Devices);

        Assert.Equal(1, device.Gaps);
        Assert.Equal(35, device.MaxGapSeconds);
        Assert.Equal(t0, device.FirstRecordedAt);
        Assert.Equal(t0.AddSeconds(60), device.LastRecordedAt);
    }

    [Fact]
    public void Snapshot_LatencyPercentiles()
    {
        var stats = new InMemoryPocStats(_time);
        var positions = Enumerable.Range(1, 100)
            .Select(i => ((long)i, Now.AddSeconds(-i), PositionOutcome.Accepted, false))
            .ToArray();
        stats.OnBatchProcessed(Processed(PositionTransport.Hub, Now, positions));

        var latency = Assert.Single(stats.GetSnapshot().Devices).Latency;

        Assert.Equal(100, latency.Samples);
        Assert.Equal(50_000, latency.P50Ms);
        Assert.Equal(95_000, latency.P95Ms);
        Assert.Equal(100_000, latency.MaxMs);
    }

    [Fact]
    public void Snapshot_SumsSanitizedFields()
    {
        var stats = new InMemoryPocStats(_time);
        stats.OnBatchProcessed(new ProcessedBatch(
            Bus1,
            PositionTransport.Hub,
            Guid.NewGuid(),
            Now,
            true,
            [
                new ProcessedPosition(Position(1, speedKmh: null, heading: null), PositionOutcome.Accepted, false, 2),
                new ProcessedPosition(Position(2, speedKmh: null), PositionOutcome.Accepted, true, 1),
                new ProcessedPosition(Position(3), PositionOutcome.Accepted, false),
            ]));

        Assert.Equal(3, Assert.Single(stats.GetSnapshot().Devices).SanitizedFields);
        Assert.Equal([2, 1, 0], stats.GetPositionLog().Select(e => e.SanitizedFields));
    }

    [Fact]
    public void Log_KeepsNullSpeedAndHeading()
    {
        var stats = new InMemoryPocStats(_time);
        stats.OnBatchProcessed(new ProcessedBatch(
            Bus1,
            PositionTransport.Hub,
            Guid.NewGuid(),
            Now,
            true,
            [new ProcessedPosition(Position(1, speedKmh: null, heading: null), PositionOutcome.Accepted, true)]));

        var entry = Assert.Single(stats.GetPositionLog());
        Assert.Null(entry.SpeedKmh);
        Assert.Null(entry.Heading);
    }

    [Fact]
    public void Memory_IsBounded()
    {
        var stats = new InMemoryPocStats(_time, maxSamplesPerDevice: 10, maxLogEntries: 25);
        for (var i = 0; i < 50; i++)
        {
            stats.OnBatchProcessed(Processed(PositionTransport.Hub, Now, (i, Now.AddSeconds(-i), PositionOutcome.Accepted, false)));
        }

        var device = Assert.Single(stats.GetSnapshot().Devices);
        Assert.Equal(50, device.Accepted);
        Assert.Equal(10, device.Latency.Samples);

        var log = stats.GetPositionLog();
        Assert.Equal(25, log.Count);
        Assert.Equal(25, log[0].Seq);
        Assert.Equal(49, log[^1].Seq);
    }
}
