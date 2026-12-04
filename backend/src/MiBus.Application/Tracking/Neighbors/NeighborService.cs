using System.Collections.Concurrent;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;

namespace MiBus.Application.Tracking.Neighbors;

public interface INeighborService
{
    ValueTask<BusNeighbors?> ForBatchAsync(LiveBusState state, CancellationToken cancellationToken);

    Task<BusNeighbors?> ComputeAsync(LiveBusState state, CancellationToken cancellationToken);
}

public sealed class NeighborService(
    ILiveBusStore store,
    EtaOptions etaOptions,
    NeighborOptions options,
    TimeProvider timeProvider) : INeighborService
{
    private readonly ConcurrentDictionary<Guid, CachedNeighbors> _cache = new();

    public int CachedCount => _cache.Count;

    public async ValueTask<BusNeighbors?> ForBatchAsync(LiveBusState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        var now = timeProvider.GetUtcNow();
        if (_cache.TryGetValue(state.BusId, out var cached)
            && cached.ShiftId == state.ShiftId
            && cached.TripSequence == state.TripSequence
            && now - cached.ComputedAt < options.RefreshInterval)
        {
            return cached.Neighbors;
        }

        var neighbors = await ComputeAsync(state, cancellationToken);
        if (neighbors is not null)
        {
            TrimCache(now);
            _cache[state.BusId] = new CachedNeighbors(state.ShiftId, state.TripSequence, now, neighbors);
        }

        return neighbors;
    }

    public async Task<BusNeighbors?> ComputeAsync(LiveBusState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.ProgressM is not { } own)
        {
            return null;
        }

        var read = await store.GetLineAsync(state.LineId, state.Direction, cancellationToken);
        if (!read.IsAvailable)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var others = read.Value
            .Where(other => other.BusId != state.BusId
                && other.TenantId == state.TenantId
                && other.RouteId == state.RouteId
                && etaOptions.IsUsable(other, now))
            .ToList();

        var ahead = others.Where(other => other.ProgressM > own).MinBy(other => other.ProgressM);
        var behind = others.Where(other => other.ProgressM < own).MaxBy(other => other.ProgressM);
        return new BusNeighbors(
            ahead is null ? null : Neighbor(ahead, ahead.ProgressM!.Value - own, etaOptions.SpeedKmhFor(state)),
            behind is null ? null : Neighbor(behind, own - behind.ProgressM!.Value, etaOptions.SpeedKmhFor(behind)),
            now);
    }

    private static BusNeighbor Neighbor(LiveBusState other, double gapM, double speedKmh)
    {
        var meters = (int)Math.Round(gapM, MidpointRounding.AwayFromZero);
        return new BusNeighbor(other.BusId, other.InternalNumber, meters, EtaOptions.Minutes(meters, speedKmh));
    }

    private void TrimCache(DateTimeOffset now)
    {
        if (_cache.Count < options.MaxCachedBuses)
        {
            return;
        }

        foreach (var (busId, entry) in _cache)
        {
            if (now - entry.ComputedAt >= options.RefreshInterval)
            {
                _cache.TryRemove(new KeyValuePair<Guid, CachedNeighbors>(busId, entry));
            }
        }

        if (_cache.Count >= options.MaxCachedBuses)
        {
            _cache.Clear();
        }
    }

    private sealed record CachedNeighbors(Guid ShiftId, int TripSequence, DateTimeOffset ComputedAt, BusNeighbors Neighbors);
}
