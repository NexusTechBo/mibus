using MiBus.Application.Persistence;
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

    private Task Run(Func<Task<int>> command) =>
        db.Database.CurrentTransaction is null
            ? throw new InvalidOperationException("Los bloqueos de fila solo tienen efecto dentro de una transacción.")
            : command();
}
