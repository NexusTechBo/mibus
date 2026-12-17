namespace MiBus.Application.Persistence;

public interface IRowLocks
{
    Task ShareDriverAsync(Guid driverId, CancellationToken cancellationToken);

    Task ShareBusAsync(Guid busId, CancellationToken cancellationToken);

    Task ShareLineAsync(Guid lineId, CancellationToken cancellationToken);

    Task LockDriverAsync(Guid driverId, CancellationToken cancellationToken);

    Task LockBusAsync(Guid busId, CancellationToken cancellationToken);

    Task LockLineAsync(Guid lineId, CancellationToken cancellationToken);

    Task LockFareTableAsync(Guid fareTableId, CancellationToken cancellationToken);

    Task LockRouteAsync(Guid routeId, CancellationToken cancellationToken);

    Task LockUserWithActiveTenantAdminsAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
}
