using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.Application.Tracking.Ingestion;

public interface IActiveShiftResolver
{
    ValueTask<ShiftAssignment?> ResolveAsync(Guid tenantId, Guid driverId, CancellationToken cancellationToken);
}

public sealed class ActiveShiftResolver(
    IServiceScopeFactory scopeFactory,
    ActiveShiftCache cache,
    TimeProvider timeProvider) : IActiveShiftResolver
{
    public async ValueTask<ShiftAssignment?> ResolveAsync(Guid tenantId, Guid driverId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (!cache.TryGet(driverId, now, out var assignment))
        {
            var generation = cache.Generation;
            assignment = await LoadAsync(tenantId, driverId, now, cancellationToken);
            cache.Set(driverId, generation, assignment, now);
        }

        return assignment is not null && assignment.TenantId == tenantId && assignment.AcceptsPositionsAt(now)
            ? assignment
            : null;
    }

    private async Task<ShiftAssignment?> LoadAsync(Guid tenantId, Guid driverId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextOverride>().Override(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var closedSince = now - ShiftAssignment.ClosedGrace;

        var shift = await (
                from s in db.Shifts.AsNoTracking()
                join bus in db.Buses on s.BusId equals bus.Id
                where s.DriverId == driverId && (s.Status == ShiftStatus.Active || s.EndedAt >= closedSince)
                orderby s.Status == ShiftStatus.Active ? 0 : 1, s.EndedAt descending
                select new
                {
                    s.Id,
                    s.TenantId,
                    s.DriverId,
                    s.BusId,
                    s.LineId,
                    bus.InternalNumber,
                    bus.Plate,
                    s.StartedAt,
                    s.EndedAt,
                    Trips = s.Trips
                        .OrderBy(t => t.Sequence)
                        .Select(t => new ShiftTripWindow(t.Id, t.Sequence, t.Direction, t.RouteId, t.StartedAt))
                        .ToList(),
                })
            .FirstOrDefaultAsync(cancellationToken);

        return shift is null
            ? null
            : new ShiftAssignment(
                shift.Id,
                shift.TenantId,
                shift.DriverId,
                shift.BusId,
                shift.LineId,
                shift.InternalNumber,
                shift.Plate,
                shift.StartedAt,
                shift.EndedAt,
                shift.Trips);
    }
}
