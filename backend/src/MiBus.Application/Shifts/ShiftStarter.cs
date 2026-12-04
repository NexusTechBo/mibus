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

public sealed class ShiftStarter(IAppDbContext db, IRowLocks rowLocks, IActiveShiftCache cache, TimeProvider timeProvider)
{
    public async Task<Guid> StartAsync(ShiftOpening opening, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(opening);
        await EnsureDriverCanStartAsync(opening.DriverId, cancellationToken);
        if (await ShiftQueries.ActiveShiftOfDriverAsync(db, opening.DriverId, cancellationToken) is { } activeShiftId)
        {
            throw ShiftRuleException.DriverInShift(activeShiftId);
        }

        var bus = await EnsureBusCanStartAsync(opening.BusId, cancellationToken);
        var routeId = await ShiftQueries.PublishedRouteAsync(db, bus.LineId, opening.Direction, cancellationToken)
            ?? throw ShiftRuleException.NoPublishedRoute(opening.Direction);

        var now = timeProvider.GetUtcNow();
        Guid? replacedDriverId = null;
        Shift shift;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                await rowLocks.ShareDriverAsync(opening.DriverId, cancellationToken);
                await rowLocks.ShareBusAsync(bus.Id, cancellationToken);
                await rowLocks.ShareLineAsync(bus.LineId, cancellationToken);
                await EnsureDriverCanStartAsync(opening.DriverId, cancellationToken);
                var locked = await EnsureBusCanStartAsync(opening.BusId, cancellationToken);
                if (locked.LineId != bus.LineId)
                {
                    await rowLocks.ShareLineAsync(locked.LineId, cancellationToken);
                    routeId = await ShiftQueries.PublishedRouteAsync(db, locked.LineId, opening.Direction, cancellationToken)
                        ?? throw ShiftRuleException.NoPublishedRoute(opening.Direction);
                }

                bus = locked;

                var current = await db.Shifts
                    .Include(s => s.Trips)
                    .SingleOrDefaultAsync(s => s.BusId == bus.Id && s.Status == ShiftStatus.Active, cancellationToken);
                if (current is not null)
                {
                    if (!opening.Takeover)
                    {
                        throw (await ShiftQueries.BusInShiftAsync(db, bus.Id, bus.InternalNumber, cancellationToken))!;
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
            catch (DbUpdateException)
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

    private async Task EnsureDriverCanStartAsync(Guid driverId, CancellationToken cancellationToken)
    {
        var driver = await db.Drivers.AsNoTracking()
            .Where(d => d.Id == driverId)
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
    }

    private async Task<StartingBus> EnsureBusCanStartAsync(Guid busId, CancellationToken cancellationToken)
    {
        var bus = await (
                from b in db.Buses.AsNoTracking()
                join line in db.Lines on b.LineId equals line.Id
                where b.Id == busId
                select new { b.Id, b.LineId, b.Status, b.InternalNumber, LineActive = line.Active })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw RequestErrors.Invalid("busId", "El bus no existe.");
        if (bus.Status != BusStatus.Active)
        {
            throw ShiftRuleException.BusUnavailable(bus.Status == BusStatus.Workshop
                ? $"El bus {bus.InternalNumber} está en taller."
                : $"El bus {bus.InternalNumber} está dado de baja.");
        }

        return bus.LineActive
            ? new StartingBus(bus.Id, bus.LineId, bus.InternalNumber)
            : throw ShiftRuleException.BusUnavailable($"La línea del bus {bus.InternalNumber} está inactiva.");
    }

    private static AuditLog Audit(ShiftOpening opening, string action, Guid shiftId, object data) =>
        opening.OpenedByUserId is { } userId
            ? AuditTrail.ByUser(userId, action, AuditEntities.Shift, shiftId, data)
            : AuditTrail.ByDriver(opening.DriverId, action, AuditEntities.Shift, shiftId, data);

    private async Task<ShiftRuleException?> ExplainConflictAsync(
        Guid driverId,
        Guid busId,
        string internalNumber,
        CancellationToken cancellationToken) =>
        await ShiftQueries.ActiveShiftOfDriverAsync(db, driverId, cancellationToken) is { } driverShiftId
            ? ShiftRuleException.DriverInShift(driverShiftId)
            : await ShiftQueries.BusInShiftAsync(db, busId, internalNumber, cancellationToken);

    private sealed record StartingBus(Guid Id, Guid LineId, string InternalNumber);
}
