using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class LiveLineCacheTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(1);

    private static readonly LiveLineKey Outbound = new(LineId, Direction.Outbound);

    private static readonly LiveLineKey Inbound = new(LineId, Direction.Inbound);

    private readonly InMemoryLiveBusStore _store = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithinTheTtl_AllReadsOfALineShareOneRedisRead()
    {
        await _store.TryUpdatePositionAsync(LiveBuses.At(500, "1"), _ct);
        var cache = Create();

        var both = await cache.GetLinesAsync([Outbound, Inbound], _ct);
        var single = await cache.GetLineAsync(LineId, Direction.Outbound, _ct);
        _time.Now = Now + Ttl - TimeSpan.FromMilliseconds(1);
        var again = await cache.GetLinesAsync([Inbound, Outbound], _ct);

        Assert.Equal(1, _store.LineReads);
        Assert.Single(both.Value[0]);
        Assert.Empty(both.Value[1]);
        Assert.Same(both.Value[0], single.Value);
        Assert.Same(both.Value[0], again.Value[1]);
    }

    [Fact]
    public async Task AfterTheTtl_TheLineIsReadAgain_AndOnlyTheMissingLinesAreRead()
    {
        var cache = Create();
        Assert.Empty((await cache.GetLineAsync(LineId, Direction.Outbound, _ct)).Value);
        await _store.TryUpdatePositionAsync(LiveBuses.At(500, "1"), _ct);

        _time.Now = Now + TimeSpan.FromMilliseconds(500);
        await cache.GetLinesAsync([Outbound, Inbound], _ct);
        _time.Now = Now + Ttl;
        var refreshed = await cache.GetLineAsync(LineId, Direction.Outbound, _ct);

        Assert.Equal(["Outbound", "Inbound", "Outbound"], ReadDirections());
        Assert.Single(refreshed.Value);
    }

    [Fact]
    public async Task ConcurrentReadsOfTheSameLine_WaitForASingleRedisRead()
    {
        await _store.TryUpdatePositionAsync(LiveBuses.At(500, "1"), _ct);
        _store.LineReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cache = Create();

        var reads = Enumerable.Range(0, 20).Select(_ => cache.GetLineAsync(LineId, Direction.Outbound, _ct)).ToList();
        var mixed = cache.GetLinesAsync([Outbound, Inbound], _ct);
        _store.LineReadGate.SetResult();
        var results = await Task.WhenAll(reads);

        Assert.All(results, read => Assert.Single(read.Value));
        Assert.True((await mixed).IsAvailable);
        Assert.Equal(["Outbound", "Inbound"], ReadDirections());
    }

    [Fact]
    public async Task AnUnavailableRead_IsNotCached()
    {
        var cache = Create();
        _store.Available = false;
        var down = await cache.GetLineAsync(LineId, Direction.Outbound, _ct);
        _store.Available = true;

        var up = await cache.GetLineAsync(LineId, Direction.Outbound, _ct);

        Assert.False(down.IsAvailable);
        Assert.True(up.IsAvailable);
        Assert.Equal(2, _store.LineReads);
    }

    [Fact]
    public async Task ACallerThatGivesUp_DoesNotCancelTheSharedRead()
    {
        await _store.TryUpdatePositionAsync(LiveBuses.At(500, "1"), _ct);
        _store.LineReadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cache = Create();
        using var impatient = new CancellationTokenSource();

        var cancelled = cache.GetLineAsync(LineId, Direction.Outbound, impatient.Token);
        var patient = cache.GetLineAsync(LineId, Direction.Outbound, _ct);
        await impatient.CancelAsync();
        _store.LineReadGate.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.Single((await patient).Value);
        Assert.Equal(1, _store.LineReads);
    }

    [Fact]
    public async Task WithZeroTtl_EveryCallReadsRedis()
    {
        var cache = new LiveLineCache(_store, Uncached, _time);

        await cache.GetLinesAsync([Outbound], _ct);
        await cache.GetLinesAsync([Outbound], _ct);

        Assert.Equal(2, _store.LineReads);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public async Task IsAvailable_ReflectsTheStore()
    {
        var cache = Create();

        Assert.True(await cache.IsAvailableAsync(_ct));
        _store.Available = false;
        _time.Now = Now + Ttl;
        Assert.False(await cache.IsAvailableAsync(_ct));
    }

    [Fact]
    public async Task ExpiredLines_ArePurged()
    {
        var cache = Create();
        await cache.GetLinesAsync([Outbound, Inbound], _ct);
        Assert.Equal(2, cache.Count);

        _time.Now = Now + TimeSpan.FromMinutes(2);
        await cache.GetLineAsync(Guid.NewGuid(), Direction.Outbound, _ct);

        Assert.Equal(1, cache.Count);
    }

    private List<string> ReadDirections() =>
        [.. _store.LineReadKeys.Select(keys => string.Join(',', keys.Select(key => key.Direction)))];

    private LiveLineCache Create() => new(_store, new LiveBusOptions { LineReadCacheTtl = Ttl }, _time);
}
