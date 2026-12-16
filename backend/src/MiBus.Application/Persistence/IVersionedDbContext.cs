using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace MiBus.Application.Persistence;

public interface IVersionedDbContext
{
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
