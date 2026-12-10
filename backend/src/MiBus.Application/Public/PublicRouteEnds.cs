using MiBus.Domain;
using MiBus.Domain.Routes;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Public;

public sealed record PublicRouteEndRow(Guid LineId, Direction Direction, string? FromName, string? ToName);

public static class PublicRouteEnds
{
    public static IQueryable<PublicRouteEndRow> Query(IPublicDbContext db, IReadOnlyCollection<Guid> lineIds)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Routes
            .Where(route => lineIds.Contains(route.LineId) && route.Status == RouteStatus.Published)
            .Select(route => new PublicRouteEndRow(
                route.LineId,
                route.Direction,
                db.Landmarks
                    .Where(landmark => landmark.RouteId == route.Id)
                    .OrderBy(landmark => landmark.ProgressM)
                    .ThenBy(landmark => landmark.Name)
                    .Select(landmark => landmark.Name)
                    .FirstOrDefault(),
                db.Landmarks
                    .Where(landmark => landmark.RouteId == route.Id)
                    .OrderByDescending(landmark => landmark.ProgressM)
                    .ThenByDescending(landmark => landmark.Name)
                    .Select(landmark => landmark.Name)
                    .FirstOrDefault()));
    }

    internal static async Task<IReadOnlyDictionary<(Guid LineId, Direction Direction), PublicRouteEndRow>> ByLineAsync(
        IPublicDbContext db,
        IReadOnlyCollection<Guid> lineIds,
        CancellationToken cancellationToken)
    {
        if (lineIds.Count == 0)
        {
            return new Dictionary<(Guid, Direction), PublicRouteEndRow>();
        }

        var rows = await Query(db, lineIds).ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => (row.LineId, row.Direction))
            .ToDictionary(group => group.Key, group => group.First());
    }

    internal static string? ToNameOf(
        this IReadOnlyDictionary<(Guid LineId, Direction Direction), PublicRouteEndRow> ends,
        Guid lineId,
        Direction direction) =>
        ends.TryGetValue((lineId, direction), out var end) ? end.ToName : null;
}
