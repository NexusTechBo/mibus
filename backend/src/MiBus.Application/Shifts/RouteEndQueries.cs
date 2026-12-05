using MiBus.Application.Persistence;
using MiBus.Domain;
using MiBus.Domain.Routes;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed record RouteEndRow(Guid LineId, Direction Direction, string? FromName, string? ToName);

public static class RouteEndQueries
{
    public static IQueryable<RouteEndRow> PublishedRouteEnds(IAppDbContext db, IReadOnlyCollection<Guid> lineIds)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Routes.AsNoTracking()
            .Where(route => lineIds.Contains(route.LineId) && route.Status == RouteStatus.Published)
            .Select(route => new RouteEndRow(
                route.LineId,
                route.Direction,
                route.Landmarks
                    .OrderBy(landmark => landmark.ProgressM)
                    .ThenBy(landmark => landmark.Name)
                    .Select(landmark => landmark.Name)
                    .FirstOrDefault(),
                route.Landmarks
                    .OrderByDescending(landmark => landmark.ProgressM)
                    .ThenByDescending(landmark => landmark.Name)
                    .Select(landmark => landmark.Name)
                    .FirstOrDefault()));
    }

    internal static async Task<IReadOnlyDictionary<Guid, IReadOnlyList<RouteEndResponse>>> ByLineAsync(
        IAppDbContext db,
        IEnumerable<Guid> lineIds,
        CancellationToken cancellationToken)
    {
        var distinct = lineIds.Distinct().ToArray();
        if (distinct.Length == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<RouteEndResponse>>();
        }

        var rows = await PublishedRouteEnds(db, distinct).ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.LineId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<RouteEndResponse>)[.. group
                    .OrderBy(row => row.Direction)
                    .Select(row => new RouteEndResponse(row.Direction, row.FromName, row.ToName))]);
    }

    internal static IReadOnlyList<RouteEndResponse> For(this IReadOnlyDictionary<Guid, IReadOnlyList<RouteEndResponse>> ends, Guid lineId) =>
        ends.TryGetValue(lineId, out var found) ? found : [];
}
