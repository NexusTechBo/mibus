using MiBus.Application.Persistence;
using MiBus.Domain.Fares;
using MiBus.Domain.Routes;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Fares;

public static class FareWarningCodes
{
    public const string ZoneOffRoute = "zone-off-route";
    public const string NoPublishedRoutes = "no-published-routes";
}

public sealed record FareZone(Guid Id, string Name, Polygon Geometry);

public static class FareWarnings
{
    public static IReadOnlyList<FareWarning> For(IReadOnlyCollection<FareZone> zones, IReadOnlyCollection<LineString> publishedRoutes)
    {
        if (zones.Count == 0)
        {
            return [];
        }

        if (publishedRoutes.Count == 0)
        {
            return
            [
                new FareWarning(
                    FareWarningCodes.NoPublishedRoutes,
                    "La línea no tiene rutas publicadas: no se puede comprobar que pase por las zonas de la tarifa."),
            ];
        }

        return [.. zones
            .Where(zone => !publishedRoutes.Any(route => zone.Geometry.Intersects(route)))
            .OrderBy(zone => zone.Name, StringComparer.Ordinal)
            .Select(zone => new FareWarning(
                FareWarningCodes.ZoneOffRoute,
                $"Ninguna ruta publicada de la línea pasa por la zona «{zone.Name}». Revise si ese tramo corresponde a esta línea."))];
    }
}

public static class FareQueries
{
    public static async Task<FareSchedule> ScheduleAsync(
        IAppDbContext db,
        IReadOnlyCollection<Guid> lineIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (lineIds.Count == 0)
        {
            return FareSchedule.Of([], now);
        }

        var published = await db.FareTables.AsNoTracking()
            .Where(t => lineIds.Contains(t.LineId) && t.Status == FareTableStatus.Published && t.EffectiveFrom != null)
            .Select(t => new { t.Id, t.LineId, t.Version, EffectiveFrom = t.EffectiveFrom!.Value })
            .ToListAsync(cancellationToken);
        return FareSchedule.Of(published.Select(t => new PublishedFare(t.Id, t.LineId, t.Version, t.EffectiveFrom)), now);
    }

    public static async Task<IReadOnlyList<FareWarning>> WarningsAsync(
        IAppDbContext db,
        Guid lineId,
        IReadOnlyCollection<FareZone> zones,
        CancellationToken cancellationToken)
    {
        if (zones.Count == 0)
        {
            return [];
        }

        var routes = await db.Routes.AsNoTracking()
            .Where(r => r.LineId == lineId && r.Status == RouteStatus.Published)
            .Select(r => r.Geometry)
            .ToListAsync(cancellationToken);
        return FareWarnings.For(zones, routes);
    }
}
