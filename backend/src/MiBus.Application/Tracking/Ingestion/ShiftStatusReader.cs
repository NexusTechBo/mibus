using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.Application.Tracking.Ingestion;

public interface IShiftStatusReader
{
    Task<bool> IsActiveAsync(Guid tenantId, Guid shiftId, CancellationToken cancellationToken);
}

public sealed class ShiftStatusReader(IServiceScopeFactory scopeFactory) : IShiftStatusReader
{
    public async Task<bool> IsActiveAsync(Guid tenantId, Guid shiftId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextOverride>().Override(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        return await db.Shifts.AsNoTracking().AnyAsync(s => s.Id == shiftId && s.Status == ShiftStatus.Active, cancellationToken);
    }
}
