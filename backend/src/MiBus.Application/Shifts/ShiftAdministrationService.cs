using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed record ShiftListFilter(
    ShiftStatus? Status = null,
    Guid? BusId = null,
    Guid? DriverId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Q = null,
    Guid? LineId = null);

public sealed class ShiftAdministrationService(
    IAppDbContext db,
    ICurrentUser currentUser,
    ShiftStarter starter,
    ShiftClosures closures,
    IShiftLiveEvents liveEvents)
{
    public Task<PagedResult<ShiftSummaryResponse>> ListAsync(ShiftListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.From is { } from && filter.To is { } to && from > to)
        {
            throw RequestErrors.Invalid("to", "La fecha final debe ser posterior a la inicial.");
        }

        if (filter.LineId == Guid.Empty)
        {
            throw RequestErrors.Invalid("lineId", "La línea no es válida.");
        }

        var term = RequestErrors.SearchTerm(filter.Q);
        var shifts = db.Shifts.AsNoTracking();
        if (filter.LineId is { } lineId)
        {
            shifts = shifts.Where(s => s.LineId == lineId);
        }

        if (filter.Status is { } status)
        {
            shifts = shifts.Where(s => s.Status == status);
        }

        if (filter.BusId is { } busId)
        {
            shifts = shifts.Where(s => s.BusId == busId);
        }

        if (filter.DriverId is { } driverId)
        {
            shifts = shifts.Where(s => s.DriverId == driverId);
        }

        if (filter.From is { } since)
        {
            var fromUtc = since.ToUniversalTime();
            shifts = shifts.Where(s => s.StartedAt >= fromUtc);
        }

        if (filter.To is { } until)
        {
            var toUtc = until.ToUniversalTime();
            shifts = shifts.Where(s => s.StartedAt < toUtc);
        }

        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            shifts = shifts.Where(s =>
                db.Buses.Any(b => b.Id == s.BusId && (b.InternalNumber.ToLower().Contains(code) || b.Plate.ToLower().Contains(code)))
                || db.Drivers.Any(d => d.Id == s.DriverId && d.FullName.ToLower().Contains(term)));
        }

        return ShiftQueries.Summaries(db, shifts).ToPagedResultAsync(page, cancellationToken);
    }

    public Task<ShiftDetailResponse?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ShiftQueries.DetailAsync(db, id, cancellationToken);

    public async Task<ShiftDetailResponse> StartAsync(StartShiftRequest request, CancellationToken cancellationToken)
    {
        var shiftId = await starter.StartAsync(
            new ShiftOpening(request.DriverId, request.BusId, request.Direction, Takeover: false, currentUser.UserId),
            cancellationToken);
        return (await GetAsync(shiftId, cancellationToken))!;
    }

    public async Task<ShiftDetailResponse?> ForceCloseAsync(Guid id, ForceCloseShiftRequest request, CancellationToken cancellationToken)
    {
        var shift = await db.Shifts.Include(s => s.Trips).SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (shift is null)
        {
            return null;
        }

        closures.ForceClose(shift, request.Note);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (await ShiftQueries.StatusAsync(db, id, cancellationToken) is not ShiftStatus.Active)
            {
                throw ShiftRuleException.ShiftClosed();
            }

            throw new ConflictException("Otra solicitud modificó el turno al mismo tiempo. Vuelva a cargarlo e intente de nuevo.");
        }

        await liveEvents.ShiftClosedAsync(shift);
        return await GetAsync(id, cancellationToken);
    }
}
