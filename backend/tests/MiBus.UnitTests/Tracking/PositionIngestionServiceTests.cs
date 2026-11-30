using MiBus.Application.Tracking;
using MiBus.Domain;
using MiBus.Infrastructure.Tracking;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class PositionIngestionServiceTests
{
    private readonly ManualTimeProvider _time = new(Now);
    private readonly InMemoryLiveBusStore _store = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly RecordingObserver _observer = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private PositionIngestionService CreateService(PositionIngestionOptions? options = null) =>
        new(new PositionBatchValidator(), _store, _notifier, _observer, _time, options ?? new PositionIngestionOptions());

    [Fact]
    public async Task Ingest_ValidBatch_AcceptsAndBroadcastsNewestWithSenderIdentity()
    {
        var service = CreateService();
        var batch = Batch(
            Guid.NewGuid(),
            Position(1, Now.AddSeconds(-15), lat: -17.1),
            Position(2, Now.AddSeconds(-10), lat: -17.2),
            Position(3, Now.AddSeconds(-5), lat: -17.3));

        var outcome = await service.IngestAsync(Bus1, batch, PositionTransport.Http, _ct);

        Assert.True(outcome.IsValid);
        Assert.Equal(new(3, 0, 0, 3), outcome.Result);
        var moved = Assert.Single(_notifier.Sent);
        Assert.Equal(Bus1.BusId, moved.BusId);
        Assert.Equal(Bus1.LineId, moved.LineId);
        Assert.Equal(Direction.Outbound, moved.Direction);
        Assert.Equal(-17.3, moved.Lat);
        Assert.Equal(Now.AddSeconds(-5), moved.RecordedAt);
    }

    [Fact]
    public async Task Ingest_WithoutSpeedAndHeading_IsAcceptedAndBroadcastsNulls()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1, speedKmh: null, heading: null)), PositionTransport.Http, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result);
        var moved = Assert.Single(_notifier.Sent);
        Assert.Null(moved.SpeedKmh);
        Assert.Null(moved.Heading);
    }

    [Theory]
    [InlineData(201.0, 90.0, null, 90.0, 1)]
    [InlineData(-1.0, 90.0, null, 90.0, 1)]
    [InlineData(35.0, 360.0, 35.0, null, 1)]
    [InlineData(35.0, -0.01, 35.0, null, 1)]
    [InlineData(-3.0, 400.0, null, null, 2)]
    [InlineData(200.0, 359.99, 200.0, 359.99, 0)]
    [InlineData(0.0, 0.0, 0.0, 0.0, 0)]
    public async Task Ingest_SpeedOrHeadingOutOfRange_IsSanitizedToNullAndAccepted(
        double speedKmh, double heading, double? expectedSpeed, double? expectedHeading, int expectedSanitized)
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1, speedKmh: speedKmh, heading: heading)), PositionTransport.Http, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result);
        var moved = Assert.Single(_notifier.Sent);
        Assert.Equal(expectedSpeed, moved.SpeedKmh);
        Assert.Equal(expectedHeading, moved.Heading);
        var processed = Assert.Single(Assert.Single(_observer.Batches).Positions);
        Assert.Equal(expectedSanitized, processed.SanitizedFields);
        Assert.Equal(expectedSpeed, processed.Position.SpeedKmh);
        Assert.Equal(expectedHeading, processed.Position.Heading);
    }

    [Fact]
    public async Task Ingest_SanitizedPosition_IsStoredSanitizedInSnapshot()
    {
        var service = CreateService();

        await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1, speedKmh: 500, heading: 720)), PositionTransport.Http, _ct);

        var snapshot = await _store.GetLineSnapshotAsync(Bus1.LineId, Bus1.Direction, _ct);
        var bus = Assert.Single(snapshot);
        Assert.Null(bus.SpeedKmh);
        Assert.Null(bus.Heading);
    }

    [Fact]
    public async Task Ingest_RejectedPosition_IsNotSanitized()
    {
        var service = CreateService();

        await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1, accuracyM: 80, speedKmh: 500)), PositionTransport.Http, _ct);

        var processed = Assert.Single(Assert.Single(_observer.Batches).Positions);
        Assert.Equal(PositionOutcome.RejectedLowAccuracy, processed.Outcome);
        Assert.Equal(0, processed.SanitizedFields);
    }

    [Fact]
    public async Task Ingest_DuplicateSeqAcrossBatches_IsCountedAndNotBroadcastAgain()
    {
        var service = CreateService();
        var sessionId = Guid.NewGuid();
        var batch = Batch(sessionId, Position(1));

        await service.IngestAsync(Bus1, batch, PositionTransport.Http, _ct);
        var second = await service.IngestAsync(Bus1, batch, PositionTransport.Hub, _ct);

        Assert.Equal(new(0, 1, 0, 1), second.Result);
        Assert.Single(_notifier.Sent);
    }

    [Fact]
    public async Task Ingest_DuplicateSeqWithinBatch_IsCounted()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1), Position(1), Position(2)), PositionTransport.Http, _ct);

        Assert.Equal(new(2, 1, 0, 2), outcome.Result);
    }

    [Fact]
    public async Task Ingest_SameSeqInAnotherSession_IsAccepted()
    {
        var service = CreateService();

        await service.IngestAsync(Bus1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Http, _ct);
        var outcome = await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1, Now.AddSeconds(-1))), PositionTransport.Http, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result);
    }

    [Fact]
    public async Task Ingest_SameSessionFromAnotherBus_IsIndependent()
    {
        var service = CreateService();
        var sessionId = Guid.NewGuid();
        var otherBus = Bus1 with { BusId = Guid.NewGuid() };

        await service.IngestAsync(Bus1, Batch(sessionId, Position(1)), PositionTransport.Http, _ct);
        var outcome = await service.IngestAsync(otherBus, Batch(sessionId, Position(1)), PositionTransport.Http, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result);
    }

    [Theory]
    [InlineData(61, 0, 0, 8.5, PositionOutcome.RejectedFutureTimestamp)]
    [InlineData(60, 0, 0, 8.5, PositionOutcome.Accepted)]
    [InlineData(0, 90.0001, -66.157, 8.5, PositionOutcome.RejectedInvalidCoordinates)]
    [InlineData(0, -90.0001, -66.157, 8.5, PositionOutcome.RejectedInvalidCoordinates)]
    [InlineData(0, -17.39, 180.0001, 8.5, PositionOutcome.RejectedInvalidCoordinates)]
    [InlineData(0, -17.39, -180.0001, 8.5, PositionOutcome.RejectedInvalidCoordinates)]
    [InlineData(0, 90, 180, 8.5, PositionOutcome.Accepted)]
    [InlineData(0, -17.39, -66.157, 50.01, PositionOutcome.RejectedLowAccuracy)]
    [InlineData(0, -17.39, -66.157, 50, PositionOutcome.Accepted)]
    public async Task Ingest_RejectionRules(
        int secondsInFuture, double lat, double lng, double accuracyM, PositionOutcome expected)
    {
        var service = CreateService();
        // lat/lng = 0 en las filas de fecha: se usan coordenadas válidas por defecto.
        var position = lat == 0 && lng == 0
            ? Position(7, Now.AddSeconds(secondsInFuture), accuracyM: accuracyM)
            : Position(7, Now.AddSeconds(secondsInFuture), lat, lng, accuracyM);

        var outcome = await service.IngestAsync(Bus1, Batch(Guid.NewGuid(), position), PositionTransport.Http, _ct);

        var isAccepted = expected == PositionOutcome.Accepted;
        Assert.Equal(new(isAccepted ? 1 : 0, 0, isAccepted ? 0 : 1, 7), outcome.Result);
        Assert.Equal(expected, Assert.Single(Assert.Single(_observer.Batches).Positions).Outcome);
        Assert.Equal(isAccepted ? 1 : 0, _notifier.Sent.Count);
    }

    [Fact]
    public async Task Ingest_RejectedPosition_IsRegisteredSoResendIsDuplicate()
    {
        var service = CreateService();
        var batch = Batch(Guid.NewGuid(), Position(1, accuracyM: 80));

        var first = await service.IngestAsync(Bus1, batch, PositionTransport.Http, _ct);
        var second = await service.IngestAsync(Bus1, batch, PositionTransport.Http, _ct);

        Assert.Equal(new(0, 0, 1, 1), first.Result);
        Assert.Equal(new(0, 1, 0, 1), second.Result);
    }

    [Fact]
    public async Task Ingest_OlderThanLastKnown_IsAcceptedButNotBroadcast()
    {
        var service = CreateService();

        await service.IngestAsync(Bus1, Batch(Guid.NewGuid(), Position(5, Now.AddSeconds(-5))), PositionTransport.Http, _ct);
        var outcome = await service.IngestAsync(
            Bus1, Batch(Guid.NewGuid(), Position(1, Now.AddSeconds(-30))), PositionTransport.Http, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result);
        Assert.Single(_notifier.Sent);
        Assert.False(Assert.Single(_observer.Batches[1].Positions).Broadcast);
    }

    [Fact]
    public async Task Ingest_BatchWithLatePositions_BroadcastsOnlyTheMostRecent()
    {
        var service = CreateService();
        var batch = Batch(
            Guid.NewGuid(),
            Position(1, Now.AddSeconds(-5), lat: -17.1),
            Position(2, Now.AddSeconds(-20), lat: -17.2),
            Position(3, Now.AddSeconds(-10), lat: -17.3));

        await service.IngestAsync(Bus1, batch, PositionTransport.Http, _ct);

        Assert.Equal(-17.1, Assert.Single(_notifier.Sent).Lat);
        Assert.Equal([true, false, false], _observer.Batches[0].Positions.Select(p => p.Broadcast));
    }

    [Fact]
    public async Task Ingest_LastSeq_IsHighestSeqIncludingRejectedAndDuplicates()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Bus1,
            Batch(Guid.NewGuid(), Position(10), Position(11), Position(11), Position(12, accuracyM: 99)),
            PositionTransport.Http,
            _ct);

        Assert.Equal(new(2, 1, 1, 12), outcome.Result);
    }

    [Fact]
    public async Task Ingest_InvalidBatch_ReturnsErrorsWithoutSideEffects()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Bus1, Batch(Guid.Empty, Position(2), Position(1)), PositionTransport.Http, _ct);

        Assert.False(outcome.IsValid);
        Assert.Contains("sessionId", outcome.Errors.Keys);
        Assert.Contains("positions", outcome.Errors.Keys);
        Assert.Empty(_notifier.Sent);
        Assert.Empty(_observer.Batches);
    }

    [Fact]
    public async Task Ingest_ReportsBatchToObserver()
    {
        var service = CreateService();
        var sessionId = Guid.NewGuid();

        await service.IngestAsync(Bus1, Batch(sessionId, Position(1), Position(1)), PositionTransport.Hub, _ct);

        var batch = Assert.Single(_observer.Batches);
        Assert.Equal(Bus1, batch.Sender);
        Assert.Equal(PositionTransport.Hub, batch.Transport);
        Assert.Equal(sessionId, batch.SessionId);
        Assert.Equal(Now, batch.ReceivedAt);
        Assert.Equal([PositionOutcome.Accepted, PositionOutcome.Duplicate], batch.Positions.Select(p => p.Outcome));
    }

    [Fact]
    public async Task Ingest_TrackedSessions_AreBounded()
    {
        var service = CreateService(new PositionIngestionOptions { MaxTrackedSessions = 10 });
        var first = Guid.NewGuid();
        await service.IngestAsync(Bus1, Batch(first, Position(1)), PositionTransport.Http, _ct);

        for (var i = 0; i < 20; i++)
        {
            _time.Now = _time.Now.AddSeconds(1);
            await service.IngestAsync(Bus1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Http, _ct);
        }

        // La primera sesión (la menos usada) se olvidó: su seq vuelve a contar como nuevo.
        var outcome = await service.IngestAsync(Bus1, Batch(first, Position(1)), PositionTransport.Http, _ct);
        Assert.Equal(new(1, 0, 0, 1), outcome.Result);
    }

    [Fact]
    public async Task Ingest_ConcurrentResendsOfSameBatch_AcceptEachPositionOnce()
    {
        var service = CreateService();
        var positions = Enumerable.Range(1, 200).Select(seq => Position(seq, Now.AddSeconds(-200 + seq))).ToArray();
        var batch = Batch(Guid.NewGuid(), positions);

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => service.IngestAsync(Bus1, batch, PositionTransport.Http, _ct), _ct)));

        Assert.Equal(200, results.Sum(r => r.Result!.Accepted));
        Assert.Equal(200 * 7, results.Sum(r => r.Result!.Duplicates));
        Assert.Single(_notifier.Sent);
    }
}
