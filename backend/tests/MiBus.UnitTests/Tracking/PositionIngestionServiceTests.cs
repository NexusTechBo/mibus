using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Projection;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Logging.Abstractions;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class PositionIngestionServiceTests
{
    private readonly ManualTimeProvider _time = new(Now);
    private readonly InMemoryLiveBusStore _store = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly RecordingObserver _observer = new();
    private readonly FakeShiftResolver _shifts = new();
    private readonly FakeRouteSource _routes = new();
    private readonly RecordingSignals _signals = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public PositionIngestionServiceTests()
    {
        _shifts.Set(Shift1);
        _routes.Add(OutboundRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000));
    }

    private PositionIngestionService CreateService(PositionIngestionOptions? options = null) =>
        new(
            new PositionBatchValidator(),
            _shifts,
            _store,
            _notifier,
            _routes,
            _observer,
            NullNeighborService.Instance,
            _signals,
            _time,
            options ?? new PositionIngestionOptions(),
            new ProjectionOptions(),
            new LiveBusOptions(),
            new EtaOptions(),
            NullLogger<PositionIngestionService>.Instance);

    private async Task<IReadOnlyList<LiveBusState>> LineAsync() => (await _store.GetLineAsync(LineId, Direction.Outbound, _ct)).Value;

    [Fact]
    public async Task Ingest_ValidBatch_AcceptsAndBroadcastsNewestWithSenderIdentity()
    {
        var service = CreateService();
        var batch = Batch(
            Guid.NewGuid(),
            Position(1, Now.AddSeconds(-15), lat: -17.1),
            Position(2, Now.AddSeconds(-10), lat: -17.2),
            Position(3, Now.AddSeconds(-5), lat: -17.3));

        var outcome = await service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct);

        Assert.True(outcome.IsValid);
        Assert.Equal(new(3, 0, 0, 3), outcome.Result! with { Progress = null });
        var moved = Assert.Single(_notifier.Sent);
        Assert.Equal(BusId, moved.BusId);
        Assert.Equal(LineId, moved.LineId);
        Assert.Equal(Direction.Outbound, moved.Direction);
        Assert.Equal(-17.3, moved.Lat);
        Assert.Equal(Now.AddSeconds(-5), moved.RecordedAt);
    }

    [Fact]
    public async Task Ingest_WithoutSpeedAndHeading_IsAcceptedAndBroadcastsNulls()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Driver1, Batch(Guid.NewGuid(), Position(1, speedKmh: null, heading: null)), PositionTransport.Hub, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result! with { Progress = null });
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
            Driver1, Batch(Guid.NewGuid(), Position(1, speedKmh: speedKmh, heading: heading)), PositionTransport.Hub, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result! with { Progress = null });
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
            Driver1, Batch(Guid.NewGuid(), Position(1, speedKmh: 500, heading: 720)), PositionTransport.Hub, _ct);

        var bus = Assert.Single(await LineAsync());
        Assert.Null(bus.SpeedKmh);
        Assert.Null(bus.Heading);
    }

    [Fact]
    public async Task Ingest_RejectedPosition_IsNotSanitized()
    {
        var service = CreateService();

        await service.IngestAsync(
            Driver1, Batch(Guid.NewGuid(), Position(1, accuracyM: 80, speedKmh: 500)), PositionTransport.Hub, _ct);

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

        await service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct);
        var second = await service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct);

        Assert.Equal(new(0, 1, 0, 1), second.Result! with { Progress = null });
        Assert.Single(_notifier.Sent);
    }

    [Fact]
    public async Task Ingest_DuplicateSeqWithinBatch_IsCounted()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Driver1, Batch(Guid.NewGuid(), Position(1), Position(1), Position(2)), PositionTransport.Hub, _ct);

        Assert.Equal(new(2, 1, 0, 2), outcome.Result! with { Progress = null });
    }

    [Fact]
    public async Task Ingest_SameSeqInAnotherSession_IsAccepted()
    {
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Hub, _ct);
        var outcome = await service.IngestAsync(
            Driver1, Batch(Guid.NewGuid(), Position(1, Now.AddSeconds(-1))), PositionTransport.Hub, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result! with { Progress = null });
    }

    [Fact]
    public async Task Ingest_SameSessionFromAnotherDriver_IsIndependent()
    {
        var service = CreateService();
        var sessionId = Guid.NewGuid();
        var otherDriver = Driver1 with { DriverId = Guid.NewGuid() };
        _shifts.Set(Shift1 with { ShiftId = Guid.NewGuid(), DriverId = otherDriver.DriverId, BusId = Guid.NewGuid() });

        await service.IngestAsync(Driver1, Batch(sessionId, Position(1)), PositionTransport.Hub, _ct);
        var outcome = await service.IngestAsync(otherDriver, Batch(sessionId, Position(1)), PositionTransport.Hub, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result! with { Progress = null });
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
        var position = lat == 0 && lng == 0
            ? Position(7, Now.AddSeconds(secondsInFuture), accuracyM: accuracyM)
            : Position(7, Now.AddSeconds(secondsInFuture), lat, lng, accuracyM);

        var outcome = await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), position), PositionTransport.Hub, _ct);

        var isAccepted = expected == PositionOutcome.Accepted;
        Assert.Equal(new(isAccepted ? 1 : 0, 0, isAccepted ? 0 : 1, 7), outcome.Result! with { Progress = null });
        Assert.Equal(expected, Assert.Single(Assert.Single(_observer.Batches).Positions).Outcome);
        Assert.Equal(isAccepted ? 1 : 0, _notifier.Sent.Count);
    }

    [Fact]
    public async Task Ingest_RejectedPosition_IsRegisteredSoResendIsDuplicate()
    {
        var service = CreateService();
        var batch = Batch(Guid.NewGuid(), Position(1, accuracyM: 80));

        var first = await service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct);
        var second = await service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct);

        Assert.Equal(new(0, 0, 1, 1), first.Result! with { Progress = null });
        Assert.Equal(new(0, 1, 0, 1), second.Result! with { Progress = null });
    }

    [Fact]
    public async Task Ingest_OlderThanLastKnown_IsAcceptedButNotBroadcast()
    {
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(5, Now.AddSeconds(-5))), PositionTransport.Hub, _ct);
        var outcome = await service.IngestAsync(
            Driver1, Batch(Guid.NewGuid(), Position(1, Now.AddSeconds(-30))), PositionTransport.Hub, _ct);

        Assert.Equal(new(1, 0, 0, 1), outcome.Result! with { Progress = null });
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

        await service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct);

        Assert.Equal(-17.1, Assert.Single(_notifier.Sent).Lat);
        Assert.Equal([true, false, false], _observer.Batches[0].Positions.Select(p => p.Broadcast));
    }

    [Fact]
    public async Task Ingest_LastSeq_IsHighestSeqIncludingRejectedAndDuplicates()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Driver1,
            Batch(Guid.NewGuid(), Position(10), Position(11), Position(11), Position(12, accuracyM: 99)),
            PositionTransport.Hub,
            _ct);

        Assert.Equal(new(2, 1, 1, 12), outcome.Result! with { Progress = null });
    }

    [Fact]
    public async Task Ingest_InvalidBatch_ReturnsErrorsWithoutSideEffects()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Driver1, Batch(Guid.Empty, Position(2), Position(1)), PositionTransport.Hub, _ct);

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

        await service.IngestAsync(Driver1, Batch(sessionId, Position(1), Position(1)), PositionTransport.Hub, _ct);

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
        await service.IngestAsync(Driver1, Batch(first, Position(1)), PositionTransport.Hub, _ct);

        for (var i = 0; i < 20; i++)
        {
            _time.Now = _time.Now.AddSeconds(1);
            await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Hub, _ct);
        }

        var outcome = await service.IngestAsync(Driver1, Batch(first, Position(1)), PositionTransport.Hub, _ct);
        Assert.Equal(new(1, 0, 0, 1), outcome.Result! with { Progress = null });
    }

    [Fact]
    public async Task Ingest_ConcurrentResendsOfSameBatch_AcceptEachPositionOnce()
    {
        var service = CreateService();
        var positions = Enumerable.Range(1, 200).Select(seq => Position(seq, Now.AddSeconds(-200 + seq))).ToArray();
        var batch = Batch(Guid.NewGuid(), positions);

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => service.IngestAsync(Driver1, batch, PositionTransport.Hub, _ct), _ct)));

        Assert.Equal(200, results.Sum(r => r.Result!.Accepted));
        Assert.Equal(200 * 7, results.Sum(r => r.Result!.Duplicates));
        Assert.Single(_notifier.Sent);
    }

    [Fact]
    public async Task Ingest_WithoutActiveShift_ReportsNoActiveShiftWithoutSideEffects()
    {
        _shifts.Set(null, Driver1.DriverId);
        var service = CreateService();

        var outcome = await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Hub, _ct);

        Assert.True(outcome.NoActiveShift);
        Assert.False(outcome.IsValid);
        Assert.Empty(_notifier.Sent);
        Assert.Empty(_observer.Batches);
    }

    [Fact]
    public async Task Ingest_InvalidBatch_IsReportedBeforeResolvingTheShift()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(Driver1, Batch(Guid.Empty, Position(1)), PositionTransport.Hub, _ct);

        Assert.False(outcome.IsValid);
        Assert.False(outcome.NoActiveShift);
        Assert.Equal(0, _shifts.Calls);
    }

    [Fact]
    public async Task Ingest_PositionsOutsideTheShift_AreRejectedAndCounted()
    {
        _shifts.Set(Shift1 with { StartedAt = Now.AddMinutes(-10) });
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Driver1,
            Batch(
                Guid.NewGuid(),
                Position(1, Now.AddMinutes(-11).AddSeconds(-1)),
                Position(2, Now.AddMinutes(-11)),
                Position(3, Now.AddSeconds(-5))),
            PositionTransport.Hub,
            _ct);

        Assert.Equal(new(2, 0, 1, 3), outcome.Result! with { Progress = null });
        Assert.Equal(
            [PositionOutcome.RejectedOutsideShift, PositionOutcome.Accepted, PositionOutcome.Accepted],
            Assert.Single(_observer.Batches).Positions.Select(p => p.Outcome));
    }

    [Fact]
    public async Task Ingest_RecentlyClosedShift_AcceptsPositionsUntilTheEndButDoesNotBroadcast()
    {
        _shifts.Set(Shift1 with { EndedAt = Now.AddMinutes(-5) });
        var service = CreateService();

        var outcome = await service.IngestAsync(
            Driver1,
            Batch(Guid.NewGuid(), Position(1, Now.AddMinutes(-6)), Position(2, Now.AddMinutes(-5).AddSeconds(10)), Position(3, Now.AddMinutes(-5).AddSeconds(11))),
            PositionTransport.Hub,
            _ct);

        Assert.Equal(new(2, 0, 1, 3, ShiftClosed: true), outcome.Result! with { Progress = null });
        Assert.Empty(_notifier.Sent);
        Assert.Empty(await LineAsync());
        var batch = Assert.Single(_observer.Batches);
        Assert.False(batch.ShiftActive);
        Assert.All(batch.Positions, p => Assert.False(p.Broadcast));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ingest_ReportsWhetherTheResolvedShiftIsClosed(bool closed)
    {
        _shifts.Set(closed ? Shift1 with { EndedAt = Now.AddMinutes(-5) } : Shift1);
        var service = CreateService();

        var outcome = await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1, Now.AddMinutes(-6))), PositionTransport.Hub, _ct);

        Assert.True(outcome.IsValid);
        Assert.Equal(1, outcome.Result!.Accepted);
        Assert.Equal(closed, outcome.Result.ShiftClosed);
    }

    [Fact]
    public async Task Ingest_AssignsEachPositionToItsTripByRecordedAt_AndBroadcastsTheNewestTripDirection()
    {
        var switchedAt = Now.AddMinutes(-1);
        _shifts.Set(Shift1 with
        {
            Trips =
            [
                Shift1.Trips[0],
                new ShiftTripWindow(Guid.NewGuid(), 2, Direction.Inbound, InboundRouteId, switchedAt),
            ],
        });
        var service = CreateService();

        await service.IngestAsync(
            Driver1,
            Batch(Guid.NewGuid(), Position(1, switchedAt.AddSeconds(-1)), Position(2, switchedAt), Position(3, switchedAt.AddSeconds(30))),
            PositionTransport.Hub,
            _ct);

        Assert.Equal(
            [Direction.Outbound, Direction.Inbound, Direction.Inbound],
            Assert.Single(_observer.Batches).Positions.Select(p => p.Direction));
        Assert.Equal(Direction.Inbound, Assert.Single(_notifier.Sent).Direction);
    }

    [Fact]
    public async Task Ingest_BusAndLineComeFromTheShift()
    {
        var otherBus = Guid.NewGuid();
        var otherLine = Guid.NewGuid();
        _shifts.Set(Shift1 with { BusId = otherBus, LineId = otherLine });
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Hub, _ct);

        var moved = Assert.Single(_notifier.Sent);
        Assert.Equal((otherBus, otherLine), (moved.BusId, moved.LineId));
        Assert.Equal(otherBus, Assert.Single(_observer.Batches).Sender.BusId);
    }
    [Fact]
    public async Task Ingest_LiveStateUnavailable_ConfirmsWithoutBroadcast()
    {
        _store.Available = false;
        var service = CreateService();

        var outcome = await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1), Position(2, Now.AddSeconds(-5))), PositionTransport.Hub, _ct);

        Assert.Equal(new(2, 0, 0, 2), outcome.Result! with { Progress = null });
        Assert.Empty(_notifier.Sent);
        var batch = Assert.Single(_observer.Batches);
        Assert.All(batch.Positions, p => Assert.False(p.Broadcast));
        Assert.All(batch.Positions, p => Assert.NotNull(p.ProgressM));
    }

    [Fact]
    public async Task Ingest_StaleWrite_IsNotBroadcast()
    {
        var service = CreateService();
        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, Now.AddSeconds(-5), 500)), PositionTransport.Hub, _ct);

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, Now.AddSeconds(-5), 520)), PositionTransport.Hub, _ct);

        Assert.Single(_notifier.Sent);
        Assert.Equal(1, _store.Writes);
    }

    [Fact]
    public async Task Ingest_BroadcastsProgressRouteLengthBusIdentityAndTenant()
    {
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, Now.AddSeconds(-5), 1830, eastM: 20)), PositionTransport.Hub, _ct);

        var moved = Assert.Single(_notifier.Sent);
        Assert.InRange(moved.ProgressM!.Value, 1828, 1832);
        Assert.Equal(3000, moved.RouteLengthM);
        Assert.Equal(("12", "9001XYZ"), (moved.InternalNumber, moved.Plate));
        Assert.Null(moved.AvgSpeedKmh);
        Assert.Equal(TenantId, Assert.Single(_notifier.Tenants));
        var stored = Assert.Single(await LineAsync());
        Assert.Equal(20, stored.OffRouteM!.Value, 1.0);
        Assert.Equal(Now, stored.ReceivedAt);
    }

    [Fact]
    public async Task Ingest_BusFarFromTheRoute_BroadcastsWithoutProgress_ButKeepsItInTheLiveState()
    {
        var service = CreateService();
        var session = Guid.NewGuid();
        await service.IngestAsync(Driver1, Batch(session, OnRoute(1, Now.AddSeconds(-10), 1830, eastM: 20)), PositionTransport.Hub, _ct);

        await service.IngestAsync(Driver1, Batch(session, OnRoute(2, Now.AddSeconds(-5), 1830, eastM: 400)), PositionTransport.Hub, _ct);

        Assert.NotNull(_notifier.Sent[0].ProgressM);
        var moved = _notifier.Sent[^1];
        Assert.Null(moved.ProgressM);
        Assert.Equal(3000, moved.RouteLengthM);
        var stored = Assert.Single(await LineAsync());
        Assert.True(stored.OffRouteM > new EtaOptions().MaxOffRouteM);
        Assert.NotNull(stored.ProgressM);
    }

    [Fact]
    public async Task Ingest_ChainsProjectionsAndComputesAverageSpeedAcrossBatches()
    {
        var service = CreateService();
        var start = Now.AddMinutes(-3);
        var session = Guid.NewGuid();

        await service.IngestAsync(
            Driver1,
            Batch(session, OnRoute(1, start, 100), OnRoute(2, start.AddSeconds(30), 250), OnRoute(3, start.AddSeconds(60), 400)),
            PositionTransport.Hub,
            _ct);
        await service.IngestAsync(Driver1, Batch(session, OnRoute(4, start.AddSeconds(90), 550)), PositionTransport.Hub, _ct);

        Assert.Equal([100.0, 250, 400], _observer.Batches[0].Positions.Select(p => Math.Round(p.ProgressM!.Value)));
        var last = _notifier.Sent[^1];
        Assert.Equal(550, last.ProgressM);
        Assert.Equal(450 / 90.0 * 3.6, last.AvgSpeedKmh!.Value, 1);
        Assert.Equal(4, (await _store.GetAsync(BusId, _ct)).Value!.Samples.Count);
    }

    [Fact]
    public async Task Ingest_NewTrip_ResetsSamplesAndUsesTheTripStartWindow()
    {
        var switchedAt = Now.AddMinutes(-1);
        _routes.Add(InboundRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000));
        var service = CreateService();
        await service.IngestAsync(
            Driver1,
            Batch(Guid.NewGuid(), OnRoute(1, switchedAt.AddMinutes(-2), 2500), OnRoute(2, switchedAt.AddSeconds(-5), 2900)),
            PositionTransport.Hub,
            _ct);
        _shifts.Set(Shift1 with
        {
            Trips = [Shift1.Trips[0], new ShiftTripWindow(Guid.NewGuid(), 2, Direction.Inbound, InboundRouteId, switchedAt)],
        });

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(3, switchedAt.AddSeconds(10), 50)), PositionTransport.Hub, _ct);

        var moved = _notifier.Sent[^1];
        Assert.Equal(Direction.Inbound, moved.Direction);
        Assert.InRange(moved.ProgressM!.Value, 48, 52);
        var state = (await _store.GetAsync(BusId, _ct)).Value!;
        Assert.Equal(2, state.TripSequence);
        Assert.Single(state.Samples);
    }

    [Fact]
    public async Task Ingest_CarriesTheOccupancyOfTheShiftIntoBusMoved()
    {
        var service = CreateService();
        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, Now.AddSeconds(-20), 100)), PositionTransport.Hub, _ct);
        await _store.SetOccupancyAsync(new LiveOccupancy(BusId, Shift1.ShiftId, OccupancyLevel.Full, Now.AddSeconds(-10)), _ct);

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, Now.AddSeconds(-5), 150)), PositionTransport.Hub, _ct);

        Assert.Equal(OccupancyLevel.Full, _notifier.Sent[^1].Occupancy);
    }

    [Fact]
    public async Task Ingest_RouteNotAvailable_StillBroadcastsWithoutProgress()
    {
        _shifts.Set(Shift1 with { Trips = [Shift1.Trips[0] with { RouteId = Guid.NewGuid() }] });
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1)), PositionTransport.Hub, _ct);

        var moved = Assert.Single(_notifier.Sent);
        Assert.Null(moved.ProgressM);
        Assert.Null(moved.RouteLengthM);
    }

    [Fact]
    public async Task Ingest_FirstPositionOfTheNewTripBeforeStartTrip_BroadcastsBusRemovedForTheOldDirection()
    {
        var switchedAt = Now.AddMinutes(-1);
        _routes.Add(InboundRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000));
        var service = CreateService();
        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, switchedAt.AddSeconds(-5), 2900)), PositionTransport.Hub, _ct);
        _shifts.Set(Shift1 with
        {
            Trips = [Shift1.Trips[0], new ShiftTripWindow(Guid.NewGuid(), 2, Direction.Inbound, InboundRouteId, switchedAt)],
        });

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(2, switchedAt.AddSeconds(5), 30)), PositionTransport.Hub, _ct);

        var (tenantId, removed) = Assert.Single(_notifier.Removed);
        Assert.Equal(TenantId, tenantId);
        Assert.Equal(new BusRemoved(BusId, LineId, Direction.Outbound, BusRemovedReason.DirectionChanged), removed);
        Assert.Equal(Direction.Inbound, _notifier.Sent[^1].Direction);
    }

    [Fact]
    public async Task Ingest_OccupancyMarkedBeforeTheFirstPosition_IsInTheFirstBusMoved()
    {
        await _store.SetOccupancyAsync(new LiveOccupancy(BusId, Shift1.ShiftId, OccupancyLevel.Seats, Now.AddSeconds(-30)), _ct);
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), OnRoute(1, Now.AddSeconds(-5), 100)), PositionTransport.Hub, _ct);

        Assert.Equal(OccupancyLevel.Seats, Assert.Single(_notifier.Sent).Occupancy);
    }

    [Fact]
    public async Task Ingest_ABatchRejectedForAccuracy_StillMarksTheShiftAsSeen()
    {
        var service = CreateService();

        var outcome = await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1, accuracyM: 99)), PositionTransport.Hub, _ct);

        Assert.Equal(1, outcome.Result!.Rejected);
        Assert.Equal(Now, _signals.Seen[Shift1.ShiftId]);
    }

    [Fact]
    public async Task Ingest_ForAClosedShift_DoesNotMarkItAsSeen()
    {
        _shifts.Set(Shift1 with { EndedAt = Now.AddMinutes(-5) });
        var service = CreateService();

        await service.IngestAsync(Driver1, Batch(Guid.NewGuid(), Position(1, Now.AddMinutes(-6))), PositionTransport.Hub, _ct);

        Assert.Empty(_signals.Seen);
    }
}
