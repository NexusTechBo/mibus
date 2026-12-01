using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;

namespace MiBus.Application.Tracking;

public interface ILiveBusStore
{
    ValueTask<bool> TryUpdateAsync(Guid tenantId, BusMoved position, CancellationToken cancellationToken);

    ValueTask<IReadOnlyList<BusMoved>> GetLineSnapshotAsync(
        Guid lineId,
        Direction direction,
        CancellationToken cancellationToken);
}
