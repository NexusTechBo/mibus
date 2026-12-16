using MiBus.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Persistence;

public static class ConcurrencyToken
{
    public const string Property = "Version";

    public const string Description =
        "Versión del registro (xmin de Postgres). Se envía tal cual al actualizar; si otro usuario lo modificó antes, la actualización responde 409 concurrency-conflict.";

    public static uint VersionOf<TEntity>(this IVersionedDbContext db, TEntity entity)
        where TEntity : class =>
        db.Entry(entity).Property<uint>(Property).CurrentValue;

    public static void ExpectVersion<TEntity>(this IVersionedDbContext db, TEntity entity, uint version)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(db);
        var token = db.Entry(entity).Property<uint>(Property);
        if (token.CurrentValue != version)
        {
            throw new ConcurrencyConflictException();
        }

        token.OriginalValue = version;
    }

    public static async Task SaveVersionedChangesAsync(this IVersionedDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException(exception);
        }
    }
}
