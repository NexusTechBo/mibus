using System.Collections.Concurrent;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;

namespace MiBus.Infrastructure.Tracking;

public sealed class InMemoryLiveBusStore : ILiveBusStore
{
    private readonly ConcurrentDictionary<Guid, LiveBus> _buses = new();

    public ValueTask<bool> TryUpdateAsync(Guid tenantId, BusMoved position, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(position);

        var candidate = new LiveBus(tenantId, position);
        while (true)
        {
            if (_buses.TryGetValue(position.BusId, out var current))
            {
                if (position.RecordedAt <= current.Position.RecordedAt)
                {
                    return ValueTask.FromResult(false);
                }

                if (_buses.TryUpdate(position.BusId, candidate, current))
                {
                    return ValueTask.FromResult(true);
                }
            }
            else if (_buses.TryAdd(position.BusId, candidate))
            {
                return ValueTask.FromResult(true);
            }
        }
    }

    public ValueTask<IReadOnlyList<BusMoved>> GetLineSnapshotAsync(
        Guid lineId,
        Direction direction,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<BusMoved> snapshot =
        [
            .. _buses.Values
                .Select(bus => bus.Position)
                .Where(position => position.LineId == lineId && position.Direction == direction)
                .OrderBy(position => position.BusId),
        ];

        return ValueTask.FromResult(snapshot);
    }

    private sealed class LiveBus(Guid tenantId, BusMoved position)
    {
        public Guid TenantId { get; } = tenantId;

        public BusMoved Position { get; } = position;
    }
}
