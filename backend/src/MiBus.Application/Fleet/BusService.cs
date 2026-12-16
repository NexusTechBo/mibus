using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Fleet;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Fleet;

public sealed class BusService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IRowLocks rowLocks,
    ShiftClosures shiftClosures,
    IShiftLiveEvents liveEvents)
{
    public Task<PagedResult<BusResponse>> ListAsync(
        Guid? lineId,
        BusStatus? status,
        string? q,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var buses = db.Buses.AsNoTracking();
        if (lineId is { } line)
        {
            buses = buses.Where(b => b.LineId == line);
        }

        if (status is { } busStatus)
        {
            buses = buses.Where(b => b.Status == busStatus);
        }

        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            buses = buses.Where(b => b.Plate.ToLower().Contains(code) || b.InternalNumber.ToLower().Contains(code));
        }

        return Project(buses).ToPagedResultAsync(page, cancellationToken);
    }

    public Task<BusResponse?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Project(db.Buses.AsNoTracking().Where(b => b.Id == id)).SingleOrDefaultAsync(cancellationToken);

    public async Task<BusResponse> CreateAsync(SaveBusRequest request, CancellationToken cancellationToken)
    {
        if (request.Status == BusStatus.Retired)
        {
            throw RequestErrors.Invalid(nameof(SaveBusRequest.Status), "No se puede registrar un bus dado de baja.");
        }

        await EnsureReferencesAsync(request, currentLineId: null, cancellationToken);
        var bus = Bus.Create(request.LineId, request.OwnerId, request.Plate, request.InternalNumber, request.VehicleType, request.Capacity);
        if (request.Status == BusStatus.Workshop)
        {
            bus.SendToWorkshop();
        }

        db.Buses.Add(bus);
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, AuditActions.BusCreated, AuditEntities.Bus, bus.Id, Snapshot(bus)));
        await db.SaveChangesAsync(cancellationToken);
        return (await GetAsync(bus.Id, cancellationToken))!;
    }

    public async Task<BusResponse?> UpdateAsync(Guid id, UpdateBusRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rowLocks.LockBusAsync(id, cancellationToken);
        var bus = await db.Buses.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (bus is null)
        {
            return null;
        }

        db.ExpectVersion(bus, request.Version);
        if (bus.Status == BusStatus.Retired)
        {
            throw new ConflictException("El bus está dado de baja y no se puede modificar.");
        }

        await EnsureReferencesAsync(request, bus.LineId, cancellationToken);
        if (request.LineId != bus.LineId
            && request.Status == BusStatus.Active
            && await ShiftQueries.BusInShiftAsync(db, bus.Id, bus.InternalNumber, cancellationToken) is { } inShift)
        {
            throw inShift;
        }

        var before = Snapshot(bus);
        var previousStatus = bus.Status;
        bus.AssignLine(request.LineId);
        bus.AssignOwner(request.OwnerId);
        bus.UpdateDetails(request.Plate, request.InternalNumber, request.VehicleType, request.Capacity);
        ChangeStatus(bus, request.Status);

        var after = Snapshot(bus);
        if (!after.Equals(before))
        {
            var action = bus.Status == BusStatus.Retired ? AuditActions.BusRetired : AuditActions.BusUpdated;
            db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, action, AuditEntities.Bus, bus.Id, after));
        }

        var closedShift = previousStatus == BusStatus.Active && bus.Status != BusStatus.Active
            ? await shiftClosures.ForceCloseForBusAsync(
                bus.Id,
                bus.Status == BusStatus.Retired ? ShiftClosures.BusRetiredNote : ShiftClosures.BusInWorkshopNote,
                cancellationToken)
            : null;
        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (closedShift is not null)
        {
            await liveEvents.ShiftClosedAsync(closedShift);
        }

        return await GetAsync(id, cancellationToken);
    }

    private static void ChangeStatus(Bus bus, BusStatus status)
    {
        switch ((bus.Status, status))
        {
            case var (current, requested) when current == requested:
                return;
            case (_, BusStatus.Retired):
                bus.Retire();
                return;
            case (BusStatus.Active, BusStatus.Workshop):
                bus.SendToWorkshop();
                return;
            case (BusStatus.Workshop, BusStatus.Active):
                bus.ReturnToService();
                return;
            default:
                throw RequestErrors.Invalid(nameof(SaveBusRequest.Status), "El estado del bus no es válido.");
        }
    }

    private async Task EnsureReferencesAsync(IBusFields request, Guid? currentLineId, CancellationToken cancellationToken)
    {
        var lineActive = await db.Lines
            .Where(l => l.Id == request.LineId)
            .Select(l => (bool?)l.Active)
            .SingleOrDefaultAsync(cancellationToken);
        if (lineActive is null)
        {
            throw RequestErrors.Invalid(nameof(SaveBusRequest.LineId), "La línea seleccionada no existe.");
        }

        if (lineActive == false && request.LineId != currentLineId)
        {
            throw RequestErrors.Invalid(nameof(SaveBusRequest.LineId), "La línea seleccionada está inactiva.");
        }

        if (request.OwnerId is { } ownerId && !await db.Owners.AnyAsync(o => o.Id == ownerId, cancellationToken))
        {
            throw RequestErrors.Invalid(nameof(SaveBusRequest.OwnerId), "El propietario seleccionado no existe.");
        }
    }

    private IQueryable<BusResponse> Project(IQueryable<Bus> buses)
    {
        var activeShifts =
            from shift in db.Shifts
            join driver in db.Drivers on shift.DriverId equals driver.Id
            join trip in db.Trips on shift.Id equals trip.ShiftId
            where shift.Status == ShiftStatus.Active && trip.EndedAt == null
            select new { Id = (Guid?)shift.Id, shift.BusId, DriverId = driver.Id, driver.FullName, trip.Direction, shift.StartedAt };

        return
            from bus in buses
            join line in db.Lines on bus.LineId equals line.Id
            join owner in db.Owners on bus.OwnerId equals (Guid?)owner.Id into owners
            from owner in owners.DefaultIfEmpty()
            join active in activeShifts on bus.Id equals active.BusId into actives
            from active in actives.DefaultIfEmpty()
            orderby line.Code, bus.InternalNumber, bus.Id
            select new BusResponse(
                bus.Id,
                bus.LineId,
                line.Code,
                bus.OwnerId,
                owner == null ? null : owner.FullName,
                bus.Plate,
                bus.InternalNumber,
                bus.VehicleType,
                bus.Capacity,
                bus.Status,
                bus.CreatedAt,
                bus.UpdatedAt,
                active.Id == null
                    ? null
                    : new BusActiveShiftResponse(active.Id.Value, active.DriverId, active.FullName, active.Direction, active.StartedAt),
                EF.Property<uint>(bus, ConcurrencyToken.Property));
    }

    private static object Snapshot(Bus bus) => new
    {
        lineId = bus.LineId,
        ownerId = bus.OwnerId,
        plate = bus.Plate,
        internalNumber = bus.InternalNumber,
        vehicleType = bus.VehicleType.ToString(),
        capacity = bus.Capacity,
        status = bus.Status.ToString(),
    };
}
