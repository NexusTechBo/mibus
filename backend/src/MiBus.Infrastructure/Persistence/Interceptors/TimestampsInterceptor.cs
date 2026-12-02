using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MiBus.Infrastructure.Persistence.Interceptors;

internal sealed class TimestampsInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
    private const string CreatedAt = "CreatedAt";
    private const string UpdatedAt = "UpdatedAt";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added)
            {
                SetIfPresent(entry, CreatedAt, now);
                SetIfPresent(entry, UpdatedAt, now);
            }
            else if (entry.State == EntityState.Modified)
            {
                SetIfPresent(entry, UpdatedAt, now);
                if (entry.Metadata.FindProperty(CreatedAt) is not null)
                {
                    entry.Property(CreatedAt).IsModified = false;
                }
            }
        }
    }

    private static void SetIfPresent(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry, string name, DateTimeOffset value)
    {
        if (entry.Metadata.FindProperty(name) is not null)
        {
            entry.Property(name).CurrentValue = value;
        }
    }
}
