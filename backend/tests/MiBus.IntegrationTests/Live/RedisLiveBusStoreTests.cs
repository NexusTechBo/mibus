using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using MiBus.Infrastructure.Tracking.Live;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using StackExchange.Redis;

namespace MiBus.IntegrationTests.Live;

public sealed class RedisLiveBusStoreTests(RedisFixture redis) : IAsyncDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly ManualTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly RedisConnection _connection = redis.CreateConnection();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _lineId = Guid.NewGuid();

    private RedisLiveBusStore Store => RedisFixture.CreateStore(_connection, _clock);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    [Fact]
    public async Task UpdatePosition_IsCompareAndSet()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid(), tripSequence: 2, secondsAgo: 10);

        Assert.Equal(LiveWriteResult.Updated, (await store.TryUpdatePositionAsync(bus, _ct)).Result);
        Assert.Equal(LiveWriteResult.Stale, (await store.TryUpdatePositionAsync(bus, _ct)).Result);
        Assert.Equal(LiveWriteResult.Stale, (await store.TryUpdatePositionAsync(bus with { RecordedAt = bus.RecordedAt.AddSeconds(-1) }, _ct)).Result);
        Assert.Equal(LiveWriteResult.Stale, (await store.TryUpdatePositionAsync(bus with { TripSequence = 1, RecordedAt = bus.RecordedAt.AddSeconds(5) }, _ct)).Result);
        Assert.Equal(LiveWriteResult.Updated, (await store.TryUpdatePositionAsync(bus with { TripSequence = 3, RecordedAt = bus.RecordedAt.AddSeconds(-30) }, _ct)).Result);

        var otherShift = bus with { ShiftId = Guid.NewGuid(), TripSequence = 1 };
        Assert.Equal(LiveWriteResult.Stale, (await store.TryUpdatePositionAsync(otherShift with { RecordedAt = bus.RecordedAt.AddSeconds(-30) }, _ct)).Result);
        Assert.Equal(LiveWriteResult.Updated, (await store.TryUpdatePositionAsync(otherShift with { RecordedAt = bus.RecordedAt.AddSeconds(5) }, _ct)).Result);

        var stored = (await store.GetAsync(bus.BusId, _ct)).Value!;
        Assert.Equal((otherShift.ShiftId, 1), (stored.ShiftId, stored.TripSequence));
    }

    [Fact]
    public async Task UpdatePosition_OfAnotherShift_DropsTheOccupancyOfThePreviousShift()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid(), secondsAgo: 20);
        await store.TryUpdatePositionAsync(bus, _ct);
        await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Full, _clock.Now), _ct);

        var sameShift = bus with { RecordedAt = bus.RecordedAt.AddSeconds(5), ProgressM = null };
        await store.TryUpdatePositionAsync(sameShift, _ct);
        var kept = (await store.GetAsync(bus.BusId, _ct)).Value!;
        await store.TryUpdatePositionAsync(bus with { ShiftId = Guid.NewGuid(), RecordedAt = bus.RecordedAt.AddSeconds(10) }, _ct);
        var replaced = (await store.GetAsync(bus.BusId, _ct)).Value!;

        Assert.Equal(OccupancyLevel.Full, kept.Occupancy);
        Assert.Null(kept.ProgressM);
        Assert.Null(replaced.Occupancy);
    }

    [Fact]
    public async Task UpdatePosition_SetsTheTtlAndCleansStaleMembers()
    {
        var store = Store;
        var database = (await _connection.GetDatabaseAsync())!;
        var stale = State(Guid.NewGuid(), Guid.NewGuid(), secondsAgo: 700);
        var fresh = State(Guid.NewGuid(), Guid.NewGuid(), secondsAgo: 5);

        await store.TryUpdatePositionAsync(stale, _ct);
        Assert.Empty((await store.GetLineAsync(_lineId, Direction.Outbound, _ct)).Value);
        Assert.Null(await database.SortedSetScoreAsync(LineKey(Direction.Outbound), stale.BusId.ToString("D")));
        var leftover = Guid.NewGuid().ToString("D");
        var oldScore = _clock.Now.AddSeconds(-601).ToUnixTimeMilliseconds();
        await database.SortedSetAddAsync(LineKey(Direction.Outbound), leftover, oldScore);
        await database.SortedSetAddAsync(TenantKey(), leftover, oldScore);

        await store.TryUpdatePositionAsync(fresh, _ct);

        var ttl = await database.KeyTimeToLiveAsync(BusKey(fresh.BusId));
        Assert.InRange(ttl!.Value.TotalSeconds, 590, 600);
        Assert.Null(await database.SortedSetScoreAsync(LineKey(Direction.Outbound), leftover));
        Assert.Null(await database.SortedSetScoreAsync(TenantKey(), leftover));
        Assert.Equal([fresh.BusId], (await store.GetTenantAsync(_tenantId, _ct)).Value.Select(s => s.BusId));
    }

    [Fact]
    public async Task Remove_OnlyWithTheCurrentShift_AndBlocksLatePositionsOfThatShift()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid(), direction: Direction.Inbound);
        await store.TryUpdatePositionAsync(bus, _ct);

        Assert.Null(await store.RemoveAsync(_tenantId, bus.BusId, Guid.NewGuid(), _lineId, _ct));
        Assert.NotNull((await store.GetAsync(bus.BusId, _ct)).Value);

        var removal = await store.RemoveAsync(_tenantId, bus.BusId, bus.ShiftId, _lineId, _ct);

        Assert.Equal(new LiveBusRemoval(bus.BusId, _lineId, Direction.Inbound), removal);
        Assert.Null((await store.GetAsync(bus.BusId, _ct)).Value);
        Assert.Empty((await store.GetLineAsync(_lineId, Direction.Inbound, _ct)).Value);
        Assert.Empty((await store.GetTenantAsync(_tenantId, _ct)).Value);
        Assert.Equal(LiveWriteResult.Stale, (await store.TryUpdatePositionAsync(bus with { RecordedAt = bus.RecordedAt.AddSeconds(5) }, _ct)).Result);
        Assert.Equal(
            LiveWriteResult.Updated,
            (await store.TryUpdatePositionAsync(bus with { ShiftId = Guid.NewGuid(), RecordedAt = bus.RecordedAt.AddSeconds(5) }, _ct)).Result);
    }

    [Fact]
    public async Task StartTrip_MovesTheBusOutOfTheOldDirection_KeepsOccupancy_AndClearsProgress()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid(), secondsAgo: 10);
        await store.TryUpdatePositionAsync(bus, _ct);
        await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Seats, _clock.Now), _ct);
        var trip = new LiveTripStart(bus.BusId, bus.ShiftId, _lineId, Direction.Outbound, Guid.NewGuid(), 2, Direction.Inbound, Guid.NewGuid());

        Assert.False(await store.StartTripAsync(trip with { ShiftId = Guid.NewGuid() }, _ct));
        Assert.True(await store.StartTripAsync(trip, _ct));
        Assert.False(await store.StartTripAsync(trip, _ct));

        var stored = (await store.GetAsync(bus.BusId, _ct)).Value!;
        Assert.Equal((2, Direction.Inbound, (int?)null, OccupancyLevel.Seats), (stored.TripSequence, stored.Direction, stored.RouteLengthM, stored.Occupancy));
        Assert.Null(stored.ProgressM);
        Assert.Empty(stored.Samples);
        Assert.Empty((await store.GetLineAsync(_lineId, Direction.Outbound, _ct)).Value);
        Assert.Empty((await store.GetLineAsync(_lineId, Direction.Inbound, _ct)).Value);

        Assert.Equal(
            LiveWriteResult.Stale,
            (await store.TryUpdatePositionAsync(bus with { RecordedAt = bus.RecordedAt.AddSeconds(5) }, _ct)).Result);
        await store.TryUpdatePositionAsync(
            bus with { TripSequence = 2, Direction = Direction.Inbound, RecordedAt = bus.RecordedAt.AddSeconds(5) }, _ct);
        Assert.Single((await store.GetLineAsync(_lineId, Direction.Inbound, _ct)).Value);
    }

    [Fact]
    public async Task SetOccupancy_BeforeTheFirstPosition_IsKeptWhenThePositionArrives()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid());

        var beforePosition = await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Empty, _clock.Now), _ct);
        await store.TryUpdatePositionAsync(bus, _ct);

        Assert.Null(beforePosition);
        var stored = (await store.GetAsync(bus.BusId, _ct)).Value!;
        Assert.Equal(OccupancyLevel.Empty, stored.Occupancy);
        Assert.Equal(_clock.Now.ToUnixTimeMilliseconds(), stored.OccupancyAt!.Value.ToUnixTimeMilliseconds());

        var afterPosition = await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Full, _clock.Now), _ct);
        Assert.Equal(OccupancyLevel.Full, afterPosition!.Occupancy);
    }

    [Fact]
    public async Task Snapshot_FiltersAndCleansInconsistentMembers()
    {
        var store = Store;
        var database = (await _connection.GetDatabaseAsync())!;
        var bus = State(Guid.NewGuid(), Guid.NewGuid());
        var otherLine = State(Guid.NewGuid(), Guid.NewGuid()) with { LineId = Guid.NewGuid() };
        await store.TryUpdatePositionAsync(bus, _ct);
        await store.TryUpdatePositionAsync(otherLine, _ct);
        var score = _clock.Now.ToUnixTimeMilliseconds();
        await database.SortedSetAddAsync(LineKey(Direction.Outbound), otherLine.BusId.ToString("D"), score);
        await database.SortedSetAddAsync(LineKey(Direction.Outbound), Guid.NewGuid().ToString("D"), score);
        await database.SortedSetAddAsync(LineKey(Direction.Outbound), "no-es-un-bus", score);

        var snapshot = (await store.GetLineAsync(_lineId, Direction.Outbound, _ct)).Value;

        Assert.Equal([bus.BusId], snapshot.Select(state => state.BusId));
        await WaitUntilAsync(async () => await database.SortedSetLengthAsync(LineKey(Direction.Outbound)) == 1);
    }

    [Fact]
    public async Task GetLines_ReadsSeveralLinesAndDirectionsInOneCall_AlignedWithTheRequest()
    {
        var store = Store;
        var database = (await _connection.GetDatabaseAsync())!;
        var outbound = State(Guid.NewGuid(), Guid.NewGuid());
        var inbound = State(Guid.NewGuid(), Guid.NewGuid(), direction: Direction.Inbound);
        var otherLine = State(Guid.NewGuid(), Guid.NewGuid()) with { LineId = Guid.NewGuid() };
        foreach (var bus in new[] { outbound, inbound, otherLine })
        {
            await store.TryUpdatePositionAsync(bus, _ct);
        }

        await database.SortedSetAddAsync(LineKey(Direction.Inbound), "no-es-un-bus", _clock.Now.ToUnixTimeMilliseconds());

        var read = await store.GetLinesAsync(
            [
                new LiveLineKey(otherLine.LineId, Direction.Outbound),
                new LiveLineKey(_lineId, Direction.Inbound),
                new LiveLineKey(Guid.NewGuid(), Direction.Outbound),
                new LiveLineKey(_lineId, (Direction)5),
                new LiveLineKey(_lineId, Direction.Outbound),
            ],
            _ct);

        Assert.True(read.IsAvailable);
        Assert.Equal(
            [[otherLine.BusId], [inbound.BusId], [], [], [outbound.BusId]],
            read.Value.Select(states => states.Select(state => state.BusId).ToArray()));
        await WaitUntilAsync(async () => await database.SortedSetLengthAsync(LineKey(Direction.Inbound)) == 1);
    }

    [Fact]
    public async Task WithoutConnectionString_ReadsAndWritesAreUnavailable()
    {
        await using var unconfigured = new RedisConnection(new RedisConnectionOptions());
        var store = RedisFixture.CreateStore(unconfigured, _clock);
        var bus = State(Guid.NewGuid(), Guid.NewGuid());

        Assert.False((await store.GetAsync(bus.BusId, _ct)).IsAvailable);
        Assert.Equal(LiveWriteResult.Unavailable, (await store.TryUpdatePositionAsync(bus, _ct)).Result);
        Assert.False((await store.GetLineAsync(_lineId, Direction.Outbound, _ct)).IsAvailable);
        Assert.False((await store.GetLinesAsync([new LiveLineKey(_lineId, Direction.Outbound)], _ct)).IsAvailable);
        Assert.False(await unconfigured.PingAsync(_ct));
    }

    [Fact]
    public async Task UpdatePosition_ReturnsTheOccupancy_AndDetectsADirectionChangeBeforeStartTrip()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid(), secondsAgo: 10);
        var first = await store.TryUpdatePositionAsync(bus, _ct);
        await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Full, _clock.Now.AddSeconds(-8)), _ct);

        var sameDirection = await store.TryUpdatePositionAsync(bus with { RecordedAt = bus.RecordedAt.AddSeconds(2) }, _ct);
        var newTrip = await store.TryUpdatePositionAsync(
            bus with { TripSequence = 2, Direction = Direction.Inbound, RecordedAt = bus.RecordedAt.AddSeconds(4) }, _ct);

        Assert.Equal(new LiveWrite(LiveWriteResult.Updated), first);
        Assert.Equal(OccupancyLevel.Full, sameDirection.Occupancy);
        Assert.Equal(_clock.Now.AddSeconds(-8).ToUnixTimeMilliseconds(), sameDirection.OccupancyAt!.Value.ToUnixTimeMilliseconds());
        Assert.Null(sameDirection.MovedFromDirection);
        Assert.Equal((LiveWriteResult.Updated, Direction.Outbound, OccupancyLevel.Full), (newTrip.Result, newTrip.MovedFromDirection, newTrip.Occupancy));
        Assert.Empty((await store.GetLineAsync(_lineId, Direction.Outbound, _ct)).Value);
        Assert.Single((await store.GetLineAsync(_lineId, Direction.Inbound, _ct)).Value);
        Assert.False(await store.StartTripAsync(
            new LiveTripStart(bus.BusId, bus.ShiftId, _lineId, Direction.Outbound, Guid.NewGuid(), 2, Direction.Inbound, Guid.NewGuid()), _ct));
    }

    [Fact]
    public async Task Remove_WithoutHash_StillBlocksLatePositionsAndOccupancyOfThatShift()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid());
        var database = (await _connection.GetDatabaseAsync())!;

        Assert.Null(await store.RemoveAsync(_tenantId, bus.BusId, bus.ShiftId, _lineId, _ct));

        var ttl = await database.KeyTimeToLiveAsync(BusKey(bus.BusId));
        Assert.InRange(ttl!.Value.TotalSeconds, 590, 600);
        Assert.Equal(LiveWriteResult.Stale, (await store.TryUpdatePositionAsync(bus, _ct)).Result);
        Assert.Null(await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Full, _clock.Now), _ct));
    }

    [Fact]
    public async Task Remove_OfAnotherShiftsOccupancyOnlyHash_LeavesItAlone()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid());
        await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Seats, _clock.Now), _ct);

        Assert.Null(await store.RemoveAsync(_tenantId, bus.BusId, Guid.NewGuid(), _lineId, _ct));
        await store.TryUpdatePositionAsync(bus, _ct);

        Assert.Equal(OccupancyLevel.Seats, (await store.GetAsync(bus.BusId, _ct)).Value!.Occupancy);
    }

    [Fact]
    public async Task SetOccupancy_OfAnotherShift_DoesNotOverwriteABusWithPosition()
    {
        var store = Store;
        var bus = State(Guid.NewGuid(), Guid.NewGuid());
        await store.TryUpdatePositionAsync(bus, _ct);

        var result = await store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, Guid.NewGuid(), OccupancyLevel.Full, _clock.Now), _ct);

        Assert.Null(result);
        var stored = (await store.GetAsync(bus.BusId, _ct)).Value!;
        Assert.Equal(bus.ShiftId, stored.ShiftId);
        Assert.Null(stored.Occupancy);
    }

    [Fact]
    public async Task GetLine_WithAnUndefinedDirection_IsEmptyAndRemovesNothing()
    {
        var store = Store;
        var database = (await _connection.GetDatabaseAsync())!;
        var bus = State(Guid.NewGuid(), Guid.NewGuid());
        await store.TryUpdatePositionAsync(bus, _ct);

        var read = await store.GetLineAsync(_lineId, (Direction)5, _ct);
        await Task.Delay(200, _ct);

        Assert.True(read.IsAvailable);
        Assert.Empty(read.Value);
        Assert.Equal(1, await database.SortedSetLengthAsync(LineKey(Direction.Outbound)));
        Assert.Single((await store.GetLineAsync(_lineId, Direction.Outbound, _ct)).Value);
    }

    [Fact]
    public async Task LazyCleanup_OnlyRemovesMembersThatAreStillInconsistent()
    {
        var store = Store;
        var database = (await _connection.GetDatabaseAsync())!;
        var consistent = State(Guid.NewGuid(), Guid.NewGuid());
        var moved = State(Guid.NewGuid(), Guid.NewGuid(), direction: Direction.Inbound);
        await store.TryUpdatePositionAsync(consistent, _ct);
        await store.TryUpdatePositionAsync(moved, _ct);
        var missing = Guid.NewGuid();
        var score = _clock.Now.ToUnixTimeMilliseconds();
        await database.SortedSetAddAsync(LineKey(Direction.Outbound), moved.BusId.ToString("D"), score);
        await database.SortedSetAddAsync(LineKey(Direction.Outbound), missing.ToString("D"), score);

        var removed = await database.ScriptEvaluateAsync(
            LiveBusScripts.RemoveInconsistentMembers,
            [LineKey(Direction.Outbound), BusKey(consistent.BusId), BusKey(moved.BusId), BusKey(missing)],
            ["line", _lineId.ToString("D"), "Outbound", consistent.BusId.ToString("D"), moved.BusId.ToString("D"), missing.ToString("D")]);

        Assert.Equal(2, (int)removed);
        Assert.Equal(
            [consistent.BusId.ToString("D")],
            (await database.SortedSetRangeByRankAsync(LineKey(Direction.Outbound))).Select(member => member.ToString()));
    }

    private LiveBusState State(
        Guid busId,
        Guid shiftId,
        int tripSequence = 1,
        int secondsAgo = 5,
        Direction direction = Direction.Outbound) => new()
        {
            BusId = busId,
            TenantId = _tenantId,
            LineId = _lineId,
            Direction = direction,
            ShiftId = shiftId,
            TripId = Guid.NewGuid(),
            TripSequence = tripSequence,
            RouteId = Guid.NewGuid(),
            RouteLengthM = 4535,
            InternalNumber = "12",
            Plate = "9001XYZ",
            Lat = -17.39,
            Lng = -66.15,
            RecordedAt = _clock.Now.AddSeconds(-secondsAgo),
            SpeedKmh = 20,
            ProgressM = 700,
            OffRouteM = 3,
            Samples = [new(1, 2)],
            ReceivedAt = _clock.Now,
        };

    private RedisKey BusKey(Guid busId) => $"{_connection.KeyPrefix}bus:{busId:D}";

    private RedisKey LineKey(Direction direction) =>
        $"{_connection.KeyPrefix}line:{_lineId:D}:{(direction == Direction.Inbound ? "inbound" : "outbound")}";

    private RedisKey TenantKey() => $"{_connection.KeyPrefix}tenant:{_tenantId:D}:buses";

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Fail("La condición no se cumplió a tiempo.");
    }
}
