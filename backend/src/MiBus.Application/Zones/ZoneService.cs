using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Fares;
using MiBus.Application.Geography;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Domain.Fares;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Zones;

public sealed class ZoneService(
    IAppDbContext db,
    ICurrentUser currentUser,
    ZonePlanner planner,
    IZoneGeometryCalculator calculator,
    TimeProvider timeProvider)
{
    public async Task<PagedResult<ZoneResponse>> ListAsync(
        ZoneStatus? status,
        string? q,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var zones = db.Zones.AsNoTracking();
        if (status is { } zoneStatus)
        {
            zones = zones.Where(z => z.Status == zoneStatus);
        }

        if (term is not null)
        {
            zones = zones.Where(z => z.Name.ToLower().Contains(term));
        }

        var result = await zones
            .OrderBy(z => z.Status)
            .ThenBy(z => z.Name)
            .ThenBy(z => z.Id)
            .ToPagedResultAsync(page, cancellationToken);
        return new PagedResult<ZoneResponse>([.. result.Items.Select(ToResponse)], result.Total, result.Page, result.PageSize);
    }

    public async Task<ZoneResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var zone = await db.Zones.AsNoTracking().SingleOrDefaultAsync(z => z.Id == id, cancellationToken);
        return zone is null ? null : ToResponse(zone);
    }

    public async Task<ZoneResponse> CreateAsync(SaveZoneRequest request, CancellationToken cancellationToken)
    {
        var shape = planner.Plan(request.Geometry);
        var zone = Zone.Create(request.Name, shape.Geometry);
        db.Zones.Add(zone);
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, AuditActions.ZoneCreated, AuditEntities.Zone, zone.Id, Snapshot(zone, shape.AreaM2)));
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(zone);
    }

    public async Task<ZoneResponse?> UpdateAsync(Guid id, SaveZoneRequest request, CancellationToken cancellationToken)
    {
        var zone = await db.Zones.SingleOrDefaultAsync(z => z.Id == id, cancellationToken);
        if (zone is null)
        {
            return null;
        }

        EnsureActive(zone);
        var shape = planner.Plan(request.Geometry);
        var before = Snapshot(zone, AreaOf(zone));
        var sameGeometry = zone.Geometry.EqualsExact(shape.Geometry);
        zone.Update(request.Name, sameGeometry ? zone.Geometry : shape.Geometry);
        var after = Snapshot(zone, shape.AreaM2);
        if (!after.Equals(before) || !sameGeometry)
        {
            db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, AuditActions.ZoneUpdated, AuditEntities.Zone, zone.Id, after));
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(zone);
    }

    public async Task<ZoneResponse?> ArchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var zone = await db.Zones.SingleOrDefaultAsync(z => z.Id == id, cancellationToken);
        if (zone is null)
        {
            return null;
        }

        EnsureActive(zone);
        await EnsureNotInUseAsync(zone, cancellationToken);
        zone.Archive();
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, AuditActions.ZoneArchived, AuditEntities.Zone, zone.Id, Snapshot(zone, AreaOf(zone))));
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(zone);
    }

    private async Task EnsureNotInUseAsync(Zone zone, CancellationToken cancellationToken)
    {
        var usages = await (
                from table in db.FareTables.AsNoTracking()
                join line in db.Lines.AsNoTracking() on table.LineId equals line.Id
                where table.Status != FareTableStatus.Archived
                      && table.Rules.Any(r => r.OriginZoneId == zone.Id || r.DestinationZoneId == zone.Id)
                orderby line.Code, table.Version
                select new { table.Id, table.LineId, LineCode = line.Code, table.Status })
            .ToListAsync(cancellationToken);
        if (usages.Count == 0)
        {
            return;
        }

        if (usages.FirstOrDefault(u => u.Status == FareTableStatus.Draft) is { } draft)
        {
            throw new ConflictException(
                $"La zona se usa en el borrador de tarifas de la línea {draft.LineCode}. Quite sus tramos antes de archivarla.");
        }

        var schedule = await FareQueries.ScheduleAsync(db, [.. usages.Select(u => u.LineId).Distinct()], timeProvider.GetUtcNow(), cancellationToken);
        if (usages.FirstOrDefault(u => schedule.IsInForceOrScheduled(u.Id)) is { } inForce)
        {
            throw new ConflictException(
                $"La zona se usa en la tarifa vigente o programada de la línea {inForce.LineCode}. " +
                "Publique una versión sin esa zona antes de archivarla.");
        }
    }

    private static void EnsureActive(Zone zone)
    {
        if (!zone.IsActive)
        {
            throw new ConflictException("La zona está archivada y no se puede modificar.");
        }
    }

    private int AreaOf(Zone zone) => (int)Math.Round(calculator.AreaM2(zone.Geometry));

    private ZoneResponse ToResponse(Zone zone) => new(
        zone.Id,
        zone.Name,
        zone.Status,
        GeoJsonGeometry.FromPolygon(zone.Geometry),
        AreaOf(zone),
        zone.CreatedAt,
        zone.UpdatedAt);

    public static object Snapshot(Zone zone, int areaM2) => new
    {
        name = zone.Name,
        status = zone.Status.ToString(),
        areaM2,
        vertices = zone.Geometry.NumPoints - 1,
    };
}
