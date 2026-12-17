using MiBus.Application.Persistence;
using MiBus.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Infrastructure.Persistence;

internal sealed class RowLocks(MiBusDbContext db) : IRowLocks
{
    public Task ShareDriverAsync(Guid driverId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM drivers WHERE id = {driverId} FOR SHARE", cancellationToken));

    public Task ShareBusAsync(Guid busId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM buses WHERE id = {busId} FOR SHARE", cancellationToken));

    public Task ShareLineAsync(Guid lineId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM lines WHERE id = {lineId} FOR SHARE", cancellationToken));

    public Task LockDriverAsync(Guid driverId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM drivers WHERE id = {driverId} FOR UPDATE", cancellationToken));

    public Task LockBusAsync(Guid busId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM buses WHERE id = {busId} FOR UPDATE", cancellationToken));

    public Task LockLineAsync(Guid lineId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM lines WHERE id = {lineId} FOR UPDATE", cancellationToken));

    public Task LockFareTableAsync(Guid fareTableId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM fare_tables WHERE id = {fareTableId} FOR UPDATE", cancellationToken));

    public Task LockRouteAsync(Guid routeId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync($"SELECT 1 FROM routes WHERE id = {routeId} FOR UPDATE", cancellationToken));

    public Task LockUserWithActiveTenantAdminsAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Run(() => db.Database.ExecuteSqlAsync(UserWithActiveTenantAdminsQuery(tenantId, userId), cancellationToken));

    internal static FormattableString UserWithActiveTenantAdminsQuery(Guid tenantId, Guid userId) => $"""
        SELECT 1 FROM users
        WHERE tenant_id = {tenantId}
          AND (id = {userId} OR (role = {nameof(UserRole.TenantAdmin)} AND status = {nameof(UserStatus.Active)}))
        ORDER BY id
        FOR NO KEY UPDATE
        """;

    private Task Run(Func<Task<int>> command) =>
        db.Database.CurrentTransaction is null
            ? throw new InvalidOperationException("Los bloqueos de fila solo tienen efecto dentro de una transacción.")
            : command();
}
