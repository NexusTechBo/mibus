using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.Infrastructure.Tracking;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class InMemoryLiveBusStoreTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid LineId = Guid.NewGuid();
    private readonly InMemoryLiveBusStore _store = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static BusMoved Moved(Guid busId, DateTimeOffset recordedAt, Direction direction = Direction.Outbound, Guid? lineId = null) =>
        new(busId, lineId ?? LineId, direction, -17.39, -66.15, 20, 90, recordedAt);

    [Fact]
    public async Task TryUpdate_NewerWins_OlderOrEqualIsIgnored()
    {
        var busId = Guid.NewGuid();

        Assert.True(await _store.TryUpdateAsync(TenantId, Moved(busId, Now), _ct));
        Assert.False(await _store.TryUpdateAsync(TenantId, Moved(busId, Now), _ct));
        Assert.False(await _store.TryUpdateAsync(TenantId, Moved(busId, Now.AddSeconds(-1)), _ct));
        Assert.True(await _store.TryUpdateAsync(TenantId, Moved(busId, Now.AddSeconds(1)), _ct));

        var snapshot = await _store.GetLineSnapshotAsync(LineId, Direction.Outbound, _ct);
        Assert.Equal(Now.AddSeconds(1), Assert.Single(snapshot).RecordedAt);
    }

    [Fact]
    public async Task GetLineSnapshot_FiltersByLineAndDirection()
    {
        var outbound = Guid.NewGuid();
        var inbound = Guid.NewGuid();
        var otherLine = Guid.NewGuid();
        await _store.TryUpdateAsync(TenantId, Moved(outbound, Now), _ct);
        await _store.TryUpdateAsync(TenantId, Moved(inbound, Now, Direction.Inbound), _ct);
        await _store.TryUpdateAsync(TenantId, Moved(otherLine, Now, lineId: Guid.NewGuid()), _ct);

        var snapshot = await _store.GetLineSnapshotAsync(LineId, Direction.Outbound, _ct);

        Assert.Equal(outbound, Assert.Single(snapshot).BusId);
    }

    [Fact]
    public async Task GetLineSnapshot_BusThatChangedDirection_MovesToNewDirection()
    {
        var busId = Guid.NewGuid();
        await _store.TryUpdateAsync(TenantId, Moved(busId, Now), _ct);
        await _store.TryUpdateAsync(TenantId, Moved(busId, Now.AddSeconds(5), Direction.Inbound), _ct);

        Assert.Empty(await _store.GetLineSnapshotAsync(LineId, Direction.Outbound, _ct));
        Assert.Single(await _store.GetLineSnapshotAsync(LineId, Direction.Inbound, _ct));
    }

    [Fact]
    public async Task TryUpdate_Concurrent_KeepsMostRecent()
    {
        var busId = Guid.NewGuid();
        var times = Enumerable.Range(0, 1000).Select(i => Now.AddMilliseconds(i)).OrderBy(_ => Random.Shared.Next()).ToArray();

        await Parallel.ForEachAsync(times, _ct, async (time, ct) => await _store.TryUpdateAsync(TenantId, Moved(busId, time), ct));

        var snapshot = await _store.GetLineSnapshotAsync(LineId, Direction.Outbound, _ct);
        Assert.Equal(Now.AddMilliseconds(999), Assert.Single(snapshot).RecordedAt);
    }
}
