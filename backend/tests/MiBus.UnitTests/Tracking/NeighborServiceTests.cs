using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Neighbors;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class NeighborServiceTests
{
    private static readonly Guid OtherRouteId = Guid.Parse("00000000-0000-0000-0000-0000000e0009");

    private readonly InMemoryLiveBusStore _store = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private NeighborService CreateService() => new(_store, new EtaOptions(), new NeighborOptions(), _time);

    private async Task<LiveBusState> AddAsync(LiveBusState bus)
    {
        await _store.TryUpdatePositionAsync(bus, _ct);
        return bus;
    }

    [Fact]
    public async Task Compute_FindsTheClosestBusAheadAndBehindOnTheSameRoute()
    {
        var me = await AddAsync(LiveBuses.At(1000, "12", avgSpeedKmh: 20));
        await AddAsync(LiveBuses.At(500, "3"));
        var behind = await AddAsync(LiveBuses.At(800, "8", avgSpeedKmh: 12));
        var ahead = await AddAsync(LiveBuses.At(1640, "27"));
        await AddAsync(LiveBuses.At(2000, "30"));
        await AddAsync(LiveBuses.At(1100, "40", routeId: OtherRouteId));
        await AddAsync(LiveBuses.At(1200, "41", recordedAt: Now.AddMinutes(-3)));
        await AddAsync(LiveBuses.At(900, "42", offRouteM: 350));

        var neighbors = await CreateService().ComputeAsync(me, _ct);

        Assert.Equal((ahead.BusId, "27", 640, 2), (neighbors!.Ahead!.BusId, neighbors.Ahead.InternalNumber, neighbors.Ahead.GapM, neighbors.Ahead.GapMinutes));
        Assert.Equal((behind.BusId, "8", 200, 1), (neighbors.Behind!.BusId, neighbors.Behind.InternalNumber, neighbors.Behind.GapM, neighbors.Behind.GapMinutes));
        Assert.Equal(Now, neighbors.ComputedAt);
    }

    [Fact]
    public async Task Compute_GapMinutes_UseTheSpeedLimits()
    {
        var me = await AddAsync(LiveBuses.At(0, "1", avgSpeedKmh: 200));
        await AddAsync(LiveBuses.At(3000, "2", avgSpeedKmh: null, speedKmh: null));
        var lead = await AddAsync(LiveBuses.At(6000, "3"));

        var forMe = await CreateService().ComputeAsync(me, _ct);
        var forLead = await CreateService().ComputeAsync(lead, _ct);

        Assert.Equal(3, forMe!.Ahead!.GapMinutes);
        Assert.Equal(18, forLead!.Behind!.GapMinutes);
    }

    [Fact]
    public async Task Compute_AtTheEndsOfTheRoute_LeavesOneSideEmpty()
    {
        var first = await AddAsync(LiveBuses.At(100, "1"));
        var last = await AddAsync(LiveBuses.At(2900, "2"));

        var forFirst = await CreateService().ComputeAsync(first, _ct);
        var forLast = await CreateService().ComputeAsync(last, _ct);

        Assert.Null(forFirst!.Behind);
        Assert.Equal(last.BusId, forFirst.Ahead!.BusId);
        Assert.Null(forLast!.Ahead);
        Assert.Equal(first.BusId, forLast.Behind!.BusId);
    }

    [Fact]
    public async Task Compute_AloneOnTheLine_ReturnsBothSidesNull()
    {
        var me = await AddAsync(LiveBuses.At(100, "1"));

        var neighbors = await CreateService().ComputeAsync(me, _ct);

        Assert.Equal((null, null), (neighbors!.Ahead, neighbors.Behind));
    }

    [Fact]
    public async Task Compute_WithoutOwnProgressOrLiveState_ReturnsNull()
    {
        var withoutProgress = await AddAsync(LiveBuses.At(null, "1"));
        var me = await AddAsync(LiveBuses.At(100, "2"));
        var service = CreateService();

        Assert.Null(await service.ComputeAsync(withoutProgress, _ct));
        _store.Available = false;
        Assert.Null(await service.ComputeAsync(me, _ct));
    }

    [Fact]
    public async Task ForBatch_ReusesTheResultForTenSecondsPerBus()
    {
        var me = await AddAsync(LiveBuses.At(1000, "1"));
        var service = CreateService();
        var first = await service.ForBatchAsync(me, _ct);

        await AddAsync(LiveBuses.At(1500, "2"));
        _time.Now = Now.AddSeconds(9);
        var cached = await service.ForBatchAsync(me, _ct);
        _time.Now = Now.AddSeconds(10);
        var refreshed = await service.ForBatchAsync(me, _ct);

        Assert.Null(first!.Ahead);
        Assert.Same(first, cached);
        Assert.Equal("2", refreshed!.Ahead!.InternalNumber);
        Assert.Equal(Now.AddSeconds(10), refreshed.ComputedAt);
    }

    [Fact]
    public async Task ForBatch_AfterChangingTrip_Recomputes()
    {
        var me = await AddAsync(LiveBuses.At(1000, "1"));
        var service = CreateService();
        var first = await service.ForBatchAsync(me, _ct);

        var next = await service.ForBatchAsync(me with { TripSequence = 2 }, _ct);

        Assert.NotSame(first, next);
    }
}
