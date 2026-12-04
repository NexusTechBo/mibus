using System.Collections.Concurrent;
using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Application.Tracking.Projection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Tracking.Ingestion;

public interface IRouteProjectionSource
{
    ValueTask<ProjectedRoute?> GetAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken);
}

public sealed record RouteGeometry(Guid TenantId, LineString Geometry, int LengthM);

public interface IRouteGeometryReader
{
    Task<RouteGeometry?> ReadAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken);
}

public sealed class RouteGeometryReader(IServiceScopeFactory scopeFactory) : IRouteGeometryReader
{
    public async Task<RouteGeometry?> ReadAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextOverride>().Override(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        return await db.Routes.AsNoTracking()
            .Where(r => r.Id == routeId)
            .Select(r => new RouteGeometry(r.TenantId, r.Geometry, r.LengthM))
            .FirstOrDefaultAsync(cancellationToken);
    }
}

public sealed class RouteProjectionCache(IRouteGeometryReader reader, IRouteProjector projector, ProjectionOptions options)
    : IRouteProjectionSource
{
    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();
    private readonly Lock _evictionLock = new();
    private long _clock;

    public int Count => _entries.Count;

    public async ValueTask<ProjectedRoute?> GetAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken)
    {
        var entry = _entries.GetOrAdd(routeId, id => new Entry(new Lazy<Task<CachedRoute?>>(() => LoadAsync(tenantId, id))));
        entry.Touch(Interlocked.Increment(ref _clock));
        if (_entries.Count > options.MaxCachedRoutes)
        {
            Evict();
        }

        CachedRoute? cached;
        try
        {
            cached = await entry.Load.Value.WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _entries.TryRemove(new KeyValuePair<Guid, Entry>(routeId, entry));
            throw;
        }

        if (cached is null)
        {
            _entries.TryRemove(new KeyValuePair<Guid, Entry>(routeId, entry));
            return null;
        }

        return cached.TenantId == tenantId ? cached.Route : null;
    }

    private async Task<CachedRoute?> LoadAsync(Guid tenantId, Guid routeId)
    {
        var geometry = await reader.ReadAsync(tenantId, routeId, CancellationToken.None);
        return geometry is null || geometry.TenantId != tenantId
            ? null
            : new CachedRoute(geometry.TenantId, projector.Create(geometry.Geometry, geometry.LengthM));
    }

    private void Evict()
    {
        lock (_evictionLock)
        {
            var excess = _entries.Count - options.MaxCachedRoutes;
            if (excess <= 0)
            {
                return;
            }

            var victims = _entries
                .OrderBy(pair => pair.Value.LastUsed)
                .Take(Math.Max(excess, options.MaxCachedRoutes / 10))
                .ToList();
            foreach (var victim in victims)
            {
                _entries.TryRemove(victim);
            }
        }
    }

    private sealed record CachedRoute(Guid TenantId, ProjectedRoute Route);

    private sealed class Entry(Lazy<Task<CachedRoute?>> load)
    {
        private long _lastUsed;

        public Lazy<Task<CachedRoute?>> Load { get; } = load;

        public long LastUsed => Volatile.Read(ref _lastUsed);

        public void Touch(long tick) => Volatile.Write(ref _lastUsed, tick);
    }
}
