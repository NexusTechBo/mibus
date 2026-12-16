using MiBus.Application.Platform;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Infrastructure.Persistence;

internal sealed class PlatformRowLocks(PlatformDbContext db) : IPlatformRowLocks
{
    public Task LockTenantAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM tenants WHERE id = {tenantId} FOR NO KEY UPDATE", cancellationToken));

    public Task LockTenantUsersAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM users WHERE tenant_id = {tenantId} ORDER BY id FOR NO KEY UPDATE", cancellationToken));

    private Task Run(Func<Task<int>> command) =>
        db.Database.CurrentTransaction is null
            ? throw new InvalidOperationException("Los bloqueos de fila solo tienen efecto dentro de una transacción.")
            : command();
}
