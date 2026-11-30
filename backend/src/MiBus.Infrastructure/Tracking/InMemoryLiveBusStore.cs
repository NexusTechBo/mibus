using System.Collections.Concurrent;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;

namespace MiBus.Infrastructure.Tracking;

/// <summary>
/// Estado vivo en memoria del proceso (PoC del Hito 1; en el Hito 4 se reemplaza por Redis).
/// Seguro para hilos: la regla "gana la más reciente" se aplica con compare-and-swap.
/// </summary>
/// <remarks>
/// La foto de una línea recorre todos los buses (O(n)); con ~2.000 buses es despreciable. Los buses
/// que dejan de reportar no se olvidan: la expiración llega con Redis y los turnos (Hito 4).
/// </remarks>
public sealed class InMemoryLiveBusStore : ILiveBusStore
{
    private readonly ConcurrentDictionary<Guid, LiveBus> _buses = new();

    /// <inheritdoc />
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

    /// <inheritdoc />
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

    // Clase (no record) para que TryUpdate compare por referencia.
    private sealed class LiveBus(Guid tenantId, BusMoved position)
    {
        public Guid TenantId { get; } = tenantId;

        public BusMoved Position { get; } = position;
    }
}
