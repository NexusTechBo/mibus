namespace MiBus.Application.Platform;

public interface IPlatformRowLocks
{
    Task LockTenantAsync(Guid tenantId, CancellationToken cancellationToken);

    Task LockTenantUsersAsync(Guid tenantId, CancellationToken cancellationToken);
}
