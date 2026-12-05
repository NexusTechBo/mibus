using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Neighbors;
using MiBus.Domain.Fleet;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed class DriverShiftService(
    IAppDbContext db,
    ICurrentDriver currentDriver,
    ShiftStarter starter,
    IShiftLiveEvents liveEvents,
    ILiveBusStore liveBusStore,
    INeighborService neighbors,
    TimeProvider timeProvider)
{
    public const string InvalidPeriodMessage = "El período no es válido. Use Today, Week o Month.";

    public static readonly TimeSpan OccupancyRepeatWindow = TimeSpan.FromSeconds(10);

    private const string ConcurrentChangeMessage = "Otra solicitud modificó el turno al mismo tiempo. Vuelva a cargarlo e intente de nuevo.";

    public async Task<DriverAssignmentResponse?> GetAssignmentAsync(CancellationToken cancellationToken)
    {
        var driverId = currentDriver.DriverId;
        var driver = await db.Drivers.AsNoTracking()
            .Where(d => d.Id == driverId)
            .Select(d => new { d.FullName, d.LicenseExpiresOn })
            .SingleOrDefaultAsync(cancellationToken);
        if (driver is null)
        {
            return null;
        }

        var today = BoliviaTime.Today(timeProvider);
        var activeShift = await ShiftQueries
            .DriverShifts(db, OwnShifts().Where(s => s.Status == ShiftStatus.Active))
            .FirstOrDefaultAsync(cancellationToken);
        var lastBusId = await OwnShifts()
            .OrderByDescending(s => s.StartedAt)
            .Select(s => (Guid?)s.BusId)
            .FirstOrDefaultAsync(cancellationToken);
        var suggestedBus = lastBusId is { } busId
            ? await AvailableBuses(busId, code: null).FirstOrDefaultAsync(cancellationToken)
            : null;

        var lineIds = new[] { activeShift?.Line.Id, suggestedBus?.LineId }.OfType<Guid>();
        var ends = await RouteEndQueries.ByLineAsync(db, lineIds, cancellationToken);
        var live = activeShift is null ? null : await LiveStateAsync(activeShift, cancellationToken);

        return new DriverAssignmentResponse(
            new AssignedDriverResponse(
                driver.FullName,
                driver.LicenseExpiresOn,
                Driver.IsLicenseExpiringSoon(driver.LicenseExpiresOn, today),
                Driver.IsLicenseExpired(driver.LicenseExpiresOn, today)),
            activeShift is null ? null : activeShift with { RouteEnds = ends.For(activeShift.Line.Id) },
            suggestedBus is null ? null : suggestedBus with { RouteEnds = ends.For(suggestedBus.LineId) },
            live is null ? null : await neighbors.ComputeAsync(live, cancellationToken),
            live is not null && live.TripId == activeShift?.CurrentTrip?.Id ? BusProgress.From(live) : null);
    }

    private async Task<LiveBusState?> LiveStateAsync(DriverShiftResponse shift, CancellationToken cancellationToken)
    {
        var live = await liveBusStore.GetAsync(shift.Bus.Id, cancellationToken);
        return live is { IsAvailable: true, Value: { } state } && state.ShiftId == shift.Id ? state : null;
    }

    public async Task<PagedResult<DriverBusOptionResponse>> ListBusesAsync(string? q, PageRequest page, CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var buses = await AvailableBuses(busId: null, term is null ? null : RequestErrors.CompactCode(term))
            .ToPagedResultAsync(page, cancellationToken);
        var ends = await RouteEndQueries.ByLineAsync(db, buses.Items.Select(bus => bus.LineId), cancellationToken);
        return buses with { Items = [.. buses.Items.Select(bus => bus with { RouteEnds = ends.For(bus.LineId) })] };
    }

    public async Task<DriverShiftResponse> StartAsync(StartDriverShiftRequest request, CancellationToken cancellationToken)
    {
        var shiftId = await starter.StartAsync(
            new ShiftOpening(currentDriver.DriverId, request.BusId, request.Direction, request.Takeover, OpenedByUserId: null),
            cancellationToken);
        return (await GetAsync(shiftId, cancellationToken))!;
    }

    public async Task<DriverShiftResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var shift = await ShiftQueries.DriverShifts(db, OwnShifts().Where(s => s.Id == id)).SingleOrDefaultAsync(cancellationToken);
        if (shift is null)
        {
            return null;
        }

        var ends = await RouteEndQueries.ByLineAsync(db, [shift.Line.Id], cancellationToken);
        return shift with { RouteEnds = ends.For(shift.Line.Id) };
    }

    public async Task<DriverShiftResponse?> SwitchDirectionAsync(
        Guid id,
        SwitchDirectionRequest request,
        CancellationToken cancellationToken)
    {
        var shift = await db.Shifts
            .Include(s => s.Trips)
            .SingleOrDefaultAsync(s => s.Id == id && s.DriverId == currentDriver.DriverId, cancellationToken);
        if (shift is null)
        {
            return null;
        }

        if (!shift.IsActive)
        {
            throw ShiftRuleException.ShiftClosed();
        }

        if (shift.CurrentTrip is { } currentTrip && currentTrip.Direction != request.Direction)
        {
            var previousDirection = currentTrip.Direction;
            var routeId = await ShiftQueries.PublishedRouteAsync(db, shift.LineId, request.Direction, cancellationToken)
                ?? throw ShiftRuleException.NoPublishedRoute(request.Direction);
            shift.SwitchDirection(request.Direction, routeId, timeProvider.GetUtcNow());
            db.Entry(shift).Property(s => s.UpdatedAt).IsModified = true;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                if (await ShiftQueries.StatusAsync(db, id, cancellationToken) is not ShiftStatus.Active)
                {
                    throw ShiftRuleException.ShiftClosed();
                }

                if (!await IsAlreadyInDirectionAsync(id, request, cancellationToken))
                {
                    throw new ConflictException(ConcurrentChangeMessage);
                }

                return await GetAsync(id, cancellationToken);
            }

            await liveEvents.TripStartedAsync(shift, previousDirection);
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task<DriverShiftResponse?> EndAsync(Guid id, CancellationToken cancellationToken)
    {
        var shift = await db.Shifts
            .Include(s => s.Trips)
            .SingleOrDefaultAsync(s => s.Id == id && s.DriverId == currentDriver.DriverId, cancellationToken);
        if (shift is null)
        {
            return null;
        }

        if (shift.End(timeProvider.GetUtcNow()))
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                if (await ShiftQueries.StatusAsync(db, id, cancellationToken) is ShiftStatus.Active)
                {
                    throw new ConflictException(ConcurrentChangeMessage);
                }
            }

            await liveEvents.ShiftClosedAsync(shift);
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task<bool> ReportOccupancyAsync(Guid id, ReportOccupancyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var shift = await db.Shifts.AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == id && s.DriverId == currentDriver.DriverId, cancellationToken);
        if (shift is null)
        {
            return false;
        }

        if (!shift.IsActive)
        {
            throw ShiftRuleException.ShiftClosed();
        }

        var now = timeProvider.GetUtcNow();
        var last = await db.OccupancyReports.AsNoTracking()
            .Where(r => r.ShiftId == id)
            .OrderByDescending(r => r.ReportedAt)
            .Select(r => new { r.Level, r.ReportedAt })
            .FirstOrDefaultAsync(cancellationToken);
        var reportedAt = now;
        if (last is not null && last.Level == request.Level && now - last.ReportedAt < OccupancyRepeatWindow)
        {
            reportedAt = last.ReportedAt;
        }
        else
        {
            var report = OccupancyReport.Report(shift, request.Level, now);
            db.OccupancyReports.Add(report);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                if (await ShiftQueries.StatusAsync(db, id, cancellationToken) is not ShiftStatus.Active)
                {
                    throw ShiftRuleException.ShiftClosed();
                }

                throw;
            }

            reportedAt = report.ReportedAt;
        }

        await liveEvents.OccupancyReportedAsync(shift, request.Level, reportedAt);
        return true;
    }

    public async Task<DriverShiftHistoryResponse> GetHistoryAsync(
        ShiftPeriod period,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(period))
        {
            throw RequestErrors.Invalid("period", InvalidPeriodMessage);
        }

        var now = timeProvider.GetUtcNow();
        var today = BoliviaTime.Today(timeProvider);
        var firstDay = period switch
        {
            ShiftPeriod.Week => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            ShiftPeriod.Month => new DateOnly(today.Year, today.Month, 1),
            _ => today,
        };
        var from = BoliviaTime.StartOfDay(firstDay);
        var inPeriod = OwnShifts().Where(s => s.StartedAt >= from);

        var rows = await inPeriod
            .Select(s => new
            {
                s.StartedAt,
                s.EndedAt,
                Trips = s.Trips.Count(),
                DistanceM = s.Trips.Sum(t => t.DistanceM),
            })
            .ToListAsync(cancellationToken);
        var totalDistance = rows.Sum(r => r.DistanceM);
        var totals = new DriverShiftTotalsResponse(
            rows.Count,
            rows.Sum(r => r.Trips),
            rows.Sum(r => Minutes(r.StartedAt, r.EndedAt, now)),
            totalDistance is > 0 ? Kilometers(totalDistance) : null);

        var shifts = await (
                from shift in inPeriod
                join bus in db.Buses on shift.BusId equals bus.Id
                join line in db.Lines on shift.LineId equals line.Id
                orderby shift.StartedAt descending, shift.Id descending
                select new
                {
                    shift.Id,
                    shift.Status,
                    Bus = new ShiftBusResponse(bus.Id, bus.InternalNumber, bus.Plate),
                    Line = new ShiftLineResponse(line.Id, line.Code, line.Name),
                    shift.StartedAt,
                    shift.EndedAt,
                    Trips = shift.Trips.Count(),
                    DistanceM = shift.Trips.Sum(t => t.DistanceM),
                })
            .ToPagedResultAsync(page, cancellationToken);

        return new DriverShiftHistoryResponse(
            period,
            from,
            totals,
            new PagedResult<DriverShiftSummaryResponse>(
                [.. shifts.Items.Select(s => new DriverShiftSummaryResponse(
                    s.Id,
                    s.Status,
                    s.Bus,
                    s.Line,
                    s.StartedAt,
                    s.EndedAt,
                    s.Trips,
                    Minutes(s.StartedAt, s.EndedAt, now),
                    s.DistanceM is > 0 ? Kilometers(s.DistanceM) : null))],
                shifts.Total,
                shifts.Page,
                shifts.PageSize));
    }

    private IQueryable<Shift> OwnShifts() =>
        db.Shifts.AsNoTracking().Where(s => s.DriverId == currentDriver.DriverId);

    private IQueryable<DriverBusOptionResponse> AvailableBuses(Guid? busId, string? code)
    {
        var buses =
            from bus in db.Buses.AsNoTracking()
            join line in db.Lines on bus.LineId equals line.Id
            where bus.Status == BusStatus.Active && line.Active
            select new { Bus = bus, Line = line };
        if (busId is { } id)
        {
            buses = buses.Where(b => b.Bus.Id == id);
        }

        if (code is not null)
        {
            buses = buses.Where(b => b.Bus.Plate.ToLower().Contains(code) || b.Bus.InternalNumber.ToLower().Contains(code));
        }

        return buses
            .OrderBy(b => b.Line.Code)
            .ThenBy(b => b.Bus.InternalNumber)
            .ThenBy(b => b.Bus.Id)
            .Select(b => new DriverBusOptionResponse(
                b.Bus.Id,
                b.Bus.InternalNumber,
                b.Bus.Plate,
                b.Line.Id,
                b.Line.Code,
                db.Shifts.Any(s => s.BusId == b.Bus.Id && s.Status == ShiftStatus.Active),
                Array.Empty<RouteEndResponse>()));
    }

    private async Task<bool> IsAlreadyInDirectionAsync(Guid id, SwitchDirectionRequest request, CancellationToken cancellationToken) =>
        await db.Trips.AsNoTracking()
            .AnyAsync(t => t.ShiftId == id && t.EndedAt == null && t.Direction == request.Direction, cancellationToken);

    private static int Minutes(DateTimeOffset startedAt, DateTimeOffset? endedAt, DateTimeOffset now) =>
        (int)Math.Max(0, ((endedAt ?? now) - startedAt).TotalMinutes);

    private static double Kilometers(int? meters) => Math.Round((meters ?? 0) / 1000.0, 1);
}
