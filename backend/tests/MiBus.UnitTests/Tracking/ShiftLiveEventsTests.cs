using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Logging.Abstractions;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class ShiftLiveEventsTests
{
    private readonly InMemoryLiveBusStore _store = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly RecordingShiftCache _cache = new();
    private readonly RecordingRelay _relay = new();
    private readonly FakeShiftStatus _status = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private ShiftLiveEvents CreateEvents() =>
        new(_cache, _store, _notifier, _relay, _status, new ManualTimeProvider(Now), new LiveBusOptions(), new EtaOptions(), NullLogger<ShiftLiveEvents>.Instance);

    [Fact]
    public async Task TripStarted_MovesTheBusOutOfTheOldDirection_AndInvalidatesTheCache()
    {
        var shift = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        await _store.TryUpdatePositionAsync(StateOf(shift), _ct);
        shift.SwitchDirection(Direction.Inbound, InboundRouteId, Now);

        await CreateEvents().TripStartedAsync(shift, Direction.Outbound);

        var (tenantId, removed) = Assert.Single(_notifier.Removed);
        Assert.Equal(shift.TenantId, tenantId);
        Assert.Equal(new BusRemoved(BusId, LineId, Direction.Outbound, BusRemovedReason.DirectionChanged), removed);
        Assert.Empty((await _store.GetLineAsync(LineId, Direction.Outbound, _ct)).Value);
        var state = (await _store.GetAsync(BusId, _ct)).Value!;
        Assert.Equal((2, Direction.Inbound, (int?)null), (state.TripSequence, state.Direction, state.RouteLengthM));
        Assert.Null(state.ProgressM);
        Assert.Equal([Driver1.DriverId], _cache.Invalidated);
    }

    [Fact]
    public async Task ShiftClosed_RemovesTheBus_AndBroadcastsShiftEnded()
    {
        var shift = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        var state = StateOf(shift);
        await _store.TryUpdatePositionAsync(state, _ct);
        shift.End(Now);

        await CreateEvents().ShiftClosedAsync(shift);

        Assert.Equal(BusRemovedReason.ShiftEnded, Assert.Single(_notifier.Removed).Removed.Reason);
        Assert.Null((await _store.GetAsync(BusId, _ct)).Value);
        Assert.Equal(LiveWriteResult.Stale, (await _store.TryUpdatePositionAsync(state with { RecordedAt = Now.AddSeconds(5) }, _ct)).Result);
        Assert.Equal([Driver1.DriverId], _cache.Invalidated);
    }

    [Fact]
    public async Task ShiftClosed_OfAReplacedShift_DoesNotRemoveTheNewShift()
    {
        var replaced = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        var current = Shift.Start(LineId, BusId, Guid.NewGuid(), Direction.Outbound, OutboundRouteId, Now);
        await _store.TryUpdatePositionAsync(StateOf(current), _ct);

        await CreateEvents().ShiftClosedAsync(replaced);

        Assert.Empty(_notifier.Removed);
        Assert.NotNull((await _store.GetAsync(BusId, _ct)).Value);
    }

    [Fact]
    public async Task WithoutRedis_EventsOnlyInvalidateTheCache()
    {
        var shift = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        await _store.TryUpdatePositionAsync(StateOf(shift), _ct);
        _store.Available = false;
        shift.SwitchDirection(Direction.Inbound, InboundRouteId, Now);
        var events = CreateEvents();

        await events.TripStartedAsync(shift, Direction.Outbound);
        shift.End(Now);
        await events.ShiftClosedAsync(shift);
        await events.OccupancyReportedAsync(shift, OccupancyLevel.Full, Now);

        Assert.Empty(_notifier.Removed);
        Assert.Empty(_notifier.Sent);
        Assert.Equal([Driver1.DriverId, Driver1.DriverId], _cache.Invalidated);
    }

    [Fact]
    public async Task OccupancyReported_WithPosition_BroadcastsBusMovedWithOccupancy()
    {
        var shift = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        var events = CreateEvents();

        await events.OccupancyReportedAsync(shift, OccupancyLevel.Seats, Now.AddSeconds(-1));
        Assert.Empty(_notifier.Sent);

        await _store.TryUpdatePositionAsync(StateOf(shift), _ct);
        await events.OccupancyReportedAsync(shift, OccupancyLevel.Full, Now);

        Assert.Equal(OccupancyLevel.Full, Assert.Single(_notifier.Sent).Occupancy);
    }

    [Fact]
    public async Task Events_InvalidateTheCacheBeforeTouchingRedis()
    {
        var shift = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        await _store.TryUpdatePositionAsync(StateOf(shift), _ct);
        var invalidatedWhenStoreWasCalled = new List<int>();
        _store.BeforeAccess = () => invalidatedWhenStoreWasCalled.Add(_cache.Invalidated.Count);
        var events = CreateEvents();
        shift.SwitchDirection(Direction.Inbound, InboundRouteId, Now);

        await events.TripStartedAsync(shift, Direction.Outbound);
        shift.End(Now);
        await events.ShiftClosedAsync(shift);

        Assert.Equal([1, 2], invalidatedWhenStoreWasCalled);
    }

    [Fact]
    public async Task OccupancyReported_AfterTheShiftWasClosed_IsIgnored()
    {
        var shift = Shift.Start(LineId, BusId, Driver1.DriverId, Direction.Outbound, OutboundRouteId, Now.AddHours(-1));
        var events = CreateEvents();
        await _store.TryUpdatePositionAsync(StateOf(shift), _ct);
        await events.ShiftClosedAsync(shift);

        await events.OccupancyReportedAsync(shift, OccupancyLevel.Full, Now);

        Assert.Empty(_notifier.Sent);
    }

    private static LiveBusState StateOf(Shift shift) => new()
    {
        BusId = shift.BusId,
        TenantId = shift.TenantId,
        LineId = shift.LineId,
        Direction = shift.CurrentTrip!.Direction,
        ShiftId = shift.Id,
        TripId = shift.CurrentTrip.Id,
        TripSequence = shift.CurrentTrip.Sequence,
        RouteId = shift.CurrentTrip.RouteId,
        RouteLengthM = 3000,
        InternalNumber = "12",
        Plate = "9001XYZ",
        Lat = -17.39,
        Lng = -66.15,
        RecordedAt = Now.AddSeconds(-2),
        ProgressM = 700,
    };

    [Fact]
    public async Task ShiftClosedElsewhere_WhenTheShiftIsClosed_InvalidatesAndBroadcastsOnce()
    {
        var relay = Relayed(Direction.Outbound);
        var events = CreateEvents();

        await events.ShiftClosedElsewhereAsync(relay);
        await events.ShiftClosedElsewhereAsync(relay);

        var (tenantId, removed) = Assert.Single(_notifier.Removed);
        Assert.Equal(TenantId, tenantId);
        Assert.Equal(new BusRemoved(BusId, LineId, Direction.Outbound, BusRemovedReason.ShiftEnded), removed);
        Assert.Equal([Driver1.DriverId, Driver1.DriverId], _cache.Invalidated);
    }

    [Fact]
    public async Task ShiftClosedElsewhere_WhenTheDatabaseStillHasItActiveOrFails_OnlyInvalidates()
    {
        _status.Active = true;
        await CreateEvents().ShiftClosedElsewhereAsync(Relayed(Direction.Outbound));
        _status.Fails = true;
        await CreateEvents().ShiftClosedElsewhereAsync(Relayed(Direction.Outbound));
        await CreateEvents().ShiftClosedElsewhereAsync(Relayed(null));

        Assert.Empty(_notifier.Removed);
        Assert.Equal(3, _cache.Invalidated.Count);
    }

    private static ShiftClosedRelay Relayed(Direction? direction) =>
        new(Guid.NewGuid(), TenantId, Shift1.ShiftId, Driver1.DriverId, BusId, LineId, direction, ShiftAutoCloseReason.Inactivity);
}
