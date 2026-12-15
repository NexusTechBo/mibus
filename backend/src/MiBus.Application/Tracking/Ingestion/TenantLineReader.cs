using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.Application.Tracking.Ingestion;

public interface ITenantLineReader
{
    Task<bool> BelongsToTenantAsync(Guid tenantId, Guid lineId, CancellationToken cancellationToken);
}

public sealed class TenantLineReader(IServiceScopeFactory scopeFactory) : ITenantLineReader
{
    public async Task<bool> BelongsToTenantAsync(Guid tenantId, Guid lineId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextOverride>().Override(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        return await db.Lines.AsNoTracking().AnyAsync(line => line.Id == lineId && line.TenantId == tenantId, cancellationToken);
    }
}
