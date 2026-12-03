using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain;
using MiBus.Domain.Auditing;
using MiBus.Domain.Fleet;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed record ShiftOpening(Guid DriverId, Guid BusId, Direction Direction, bool Takeover, Guid? OpenedByUserId);

public sealed class ShiftStarter(IAppDbContext db, IActiveShiftCache cache, TimeProvider timeProvider)
{
    public async Task<Guid> StartAsync(ShiftOpening opening, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opening);
        var driver = await db.Drivers.AsNoTracking()
            .Where(d => d.Id == opening.DriverId)
            .Select(d => new { d.Status, d.LicenseExpiresOn })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw RequestErrors.Invalid("driverId", "El chofer no existe.");
        if (driver.Status != DriverStatus.Active)
        {
            throw ShiftRuleException.DriverSuspended();
        }

        if (Driver.IsLicenseExpired(driver.LicenseExpiresOn, BoliviaTime.Today(timeProvider)))
        {
            throw ShiftRuleException.LicenseExpired(driver.LicenseExpiresOn);
        }

        if (await ShiftQueries.ActiveShiftOfDriverAsync(db, opening.DriverId, cancellationToken) is { } activeShiftId)
        {
            throw ShiftRuleException.DriverInShift(activeShiftId);
        }

        var bus = await (
                from b in db.Buses.AsNoTracking()
                join line in db.Lines on b.LineId equals line.Id
                where b.Id == opening.BusId
                select new { b.Id, b.LineId, b.Status, b.InternalNumber, LineActive = line.Active })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw RequestErrors.Invalid("busId", "El bus no existe.");
        if (bus.Status != BusStatus.Active)
        {
            throw ShiftRuleException.BusUnavailable(bus.Status == BusStatus.Workshop
                ? $"El bus {bus.InternalNumber} está en taller."
                : $"El bus {bus.InternalNumber} está dado de baja.");
        }

        if (!bus.LineActive)
        {
            throw ShiftRuleException.BusUnavailable($"La línea del bus {bus.InternalNumber} está inactiva.");
        }

        var routeId = await ShiftQueries.PublishedRouteAsync(db, bus.LineId, opening.Direction, cancellationToken)
            ?? throw ShiftRuleException.NoPublishedRoute(opening.Direction);

        var now = timeProvider.GetUtcNow();
        Guid? replacedDriverId = null;
        Shift shift;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                var current = await db.Shifts
                    .Include(s => s.Trips)
                    .SingleOrDefaultAsync(s => s.BusId == bus.Id && s.Status == ShiftStatus.Active, cancellationToken);
                if (current is not null)
                {
                    if (!opening.Takeover)
                    {
                        throw await BusInShiftAsync(current.Id, current.DriverId, bus.InternalNumber, cancellationToken);
                    }

                    current.Replace(now, opening.OpenedByUserId);
                    replacedDriverId = current.DriverId;
                    db.AuditLogs.Add(Audit(
                        opening,
                        AuditActions.ShiftTakenOver,
                        current.Id,
                        new { busId = bus.Id, replacedDriverId = current.DriverId, driverId = opening.DriverId }));
                    await db.SaveChangesAsync(cancellationToken);
                }

                shift = Shift.Start(bus.LineId, bus.Id, opening.DriverId, opening.Direction, routeId, now, opening.OpenedByUserId);
                db.Shifts.Add(shift);
                if (opening.OpenedByUserId is not null)
                {
                    db.AuditLogs.Add(Audit(
                        opening,
                        AuditActions.ShiftCreatedByCentral,
                        shift.Id,
                        new { busId = bus.Id, driverId = opening.DriverId, direction = opening.Direction.ToString() }));
                }

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException error) when (error is not DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                var explained = await ExplainConflictAsync(opening.DriverId, bus.Id, bus.InternalNumber, cancellationToken);
                if (explained is null)
                {
                    throw;
                }

                throw explained;
            }
        }

        cache.Invalidate(opening.DriverId);
        if (replacedDriverId is { } replaced)
        {
            cache.Invalidate(replaced);
        }

        return shift.Id;
    }

    private static AuditLog Audit(ShiftOpening opening, string action, Guid shiftId, object data) =>
        opening.OpenedByUserId is { } userId
            ? AuditTrail.ByUser(userId, action, AuditEntities.Shift, shiftId, data)
            : AuditTrail.ByDriver(opening.DriverId, action, AuditEntities.Shift, shiftId, data);

    private async Task<ShiftRuleException?> ExplainConflictAsync(
        Guid driverId,
        Guid busId,
        string internalNumber,
        CancellationToken cancellationToken)
    {
        if (await ShiftQueries.ActiveShiftOfDriverAsync(db, driverId, cancellationToken) is { } driverShiftId)
        {
            return ShiftRuleException.DriverInShift(driverShiftId);
        }

        var busShift = await db.Shifts.AsNoTracking()
            .Where(s => s.BusId == busId && s.Status == ShiftStatus.Active)
            .Select(s => new { s.Id, s.DriverId })
            .FirstOrDefaultAsync(cancellationToken);
        return busShift is null
            ? null
            : await BusInShiftAsync(busShift.Id, busShift.DriverId, internalNumber, cancellationToken);
    }

    private async Task<ShiftRuleException> BusInShiftAsync(
        Guid shiftId,
        Guid driverId,
        string internalNumber,
        CancellationToken cancellationToken)
    {
        var driverName = await db.Drivers.AsNoTracking()
            .Where(d => d.Id == driverId)
            .Select(d => d.FullName)
            .SingleAsync(cancellationToken);
        return ShiftRuleException.BusInShift(shiftId, internalNumber, driverName);
    }
}
