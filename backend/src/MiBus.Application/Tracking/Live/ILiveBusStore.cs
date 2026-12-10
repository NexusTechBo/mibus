using MiBus.Domain;

namespace MiBus.Application.Tracking.Live;

public interface ILiveBusStore
{
    Task<LiveRead<LiveBusState?>> GetAsync(Guid busId, CancellationToken cancellationToken);

    Task<LiveWrite> TryUpdatePositionAsync(LiveBusState state, CancellationToken cancellationToken);

    Task<bool> StartTripAsync(LiveTripStart trip, CancellationToken cancellationToken);

    Task<LiveBusRemoval?> RemoveAsync(Guid tenantId, Guid busId, Guid shiftId, Guid lineId, CancellationToken cancellationToken);

    Task<LiveBusState?> SetOccupancyAsync(LiveOccupancy occupancy, CancellationToken cancellationToken);

    Task<LiveRead<IReadOnlyList<LiveBusState>>> GetLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken);

    Task<LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>> GetLinesAsync(
        IReadOnlyList<LiveLineKey> lines,
        CancellationToken cancellationToken);

    Task<LiveRead<IReadOnlyList<LiveBusState>>> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken);
}
