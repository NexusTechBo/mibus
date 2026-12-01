using MiBus.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MiBus.Infrastructure.Persistence.Interceptors;

internal sealed class TenantSaveChangesInterceptor : SaveChangesInterceptor
{
    public static readonly TenantSaveChangesInterceptor Instance = new();

    private TenantSaveChangesInterceptor()
    {
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyTenant(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyTenant(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void ApplyTenant(DbContext? context)
    {
        if (context is not ITenantBoundContext bound)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                || entry.Entity is not (ITenantOwned or ITenantScoped))
            {
                continue;
            }

            var tenantId = bound.CurrentTenantId
                ?? throw new InvalidOperationException(
                    $"No se puede guardar {entry.Metadata.ClrType.Name} sin un tenant resuelto.");
            Apply(entry, tenantId);
        }
    }

    private static void Apply(EntityEntry entry, Guid tenantId)
    {
        var property = entry.Property(nameof(ITenantOwned.TenantId));
        var current = property.CurrentValue as Guid?;
        var isUnset = current is null || current == Guid.Empty;

        if (entry.State == EntityState.Added && isUnset)
        {
            property.CurrentValue = tenantId;
            return;
        }

        var original = property.OriginalValue as Guid?;
        if (current != tenantId || (entry.State != EntityState.Added && original != tenantId))
        {
            throw new InvalidOperationException(
                $"{entry.Metadata.ClrType.Name} pertenece a otro tenant y no se puede guardar en el tenant actual.");
        }
    }
}
