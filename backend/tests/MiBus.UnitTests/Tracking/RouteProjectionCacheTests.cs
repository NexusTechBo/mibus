using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Projection;
using MiBus.Infrastructure.Geography;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class RouteProjectionCacheTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetAsync_ConcurrentRequests_LoadTheRouteOnce()
    {
        var reader = new CountingReader(delay: TimeSpan.FromMilliseconds(50));
        var cache = new RouteProjectionCache(reader, new Utm19SRouteProjector(), new ProjectionOptions());
        var routeId = Guid.NewGuid();

        var routes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => cache.GetAsync(TenantId, routeId, _ct).AsTask()));

        Assert.Equal(1, reader.Reads(routeId));
        Assert.All(routes, route => Assert.Same(routes[0], route));
        Assert.Equal(3000, routes[0]!.LengthM);
    }

    [Fact]
    public async Task GetAsync_BeyondTheLimit_EvictsTheLeastRecentlyUsed()
    {
        var reader = new CountingReader();
        var cache = new RouteProjectionCache(reader, new Utm19SRouteProjector(), new ProjectionOptions { MaxCachedRoutes = 2 });
        var (first, second, third) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await cache.GetAsync(TenantId, first, _ct);
        await cache.GetAsync(TenantId, second, _ct);
        await cache.GetAsync(TenantId, first, _ct);
        await cache.GetAsync(TenantId, third, _ct);
        await cache.GetAsync(TenantId, first, _ct);
        await cache.GetAsync(TenantId, second, _ct);

        Assert.Equal(1, reader.Reads(first));
        Assert.Equal(2, reader.Reads(second));
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public async Task GetAsync_OtherTenant_DoesNotGetTheCachedRoute()
    {
        var reader = new CountingReader();
        var cache = new RouteProjectionCache(reader, new Utm19SRouteProjector(), new ProjectionOptions());
        var routeId = Guid.NewGuid();

        Assert.NotNull(await cache.GetAsync(TenantId, routeId, _ct));
        Assert.Null(await cache.GetAsync(Guid.NewGuid(), routeId, _ct));
        Assert.NotNull(await cache.GetAsync(TenantId, routeId, _ct));
        Assert.Equal(1, reader.Reads(routeId));
    }

    [Fact]
    public async Task GetAsync_MissingRoute_IsNotCached()
    {
        var reader = new CountingReader { Missing = true };
        var cache = new RouteProjectionCache(reader, new Utm19SRouteProjector(), new ProjectionOptions());
        var routeId = Guid.NewGuid();

        Assert.Null(await cache.GetAsync(TenantId, routeId, _ct));
        Assert.Null(await cache.GetAsync(TenantId, routeId, _ct));

        Assert.Equal(2, reader.Reads(routeId));
        Assert.Equal(0, cache.Count);
    }

    private sealed class CountingReader(TimeSpan delay = default) : IRouteGeometryReader
    {
        private readonly Dictionary<Guid, int> _reads = [];

        public bool Missing { get; init; }

        public int Reads(Guid routeId)
        {
            lock (_reads)
            {
                return _reads.GetValueOrDefault(routeId);
            }
        }

        public async Task<RouteGeometry?> ReadAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken)
        {
            lock (_reads)
            {
                _reads[routeId] = _reads.GetValueOrDefault(routeId) + 1;
            }

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken);
            }

            return Missing ? null : new RouteGeometry(tenantId, TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000);
        }
    }
}
