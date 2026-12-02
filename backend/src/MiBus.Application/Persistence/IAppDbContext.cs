using MiBus.Domain.Auditing;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace MiBus.Application.Persistence;

public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }

    DbSet<Line> Lines { get; }

    DbSet<User> Users { get; }

    DbSet<Owner> Owners { get; }

    DbSet<Bus> Buses { get; }

    DbSet<Driver> Drivers { get; }

    DbSet<AuditLog> AuditLogs { get; }

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
