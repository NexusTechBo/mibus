using MiBus.Application.Common;
using MiBus.Application.Geography;
using MiBus.Domain.Routes;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Public;

public sealed class PublicLineService(IPublicDbContext db, PublicFareService fares)
{
    public const int MaxResults = 50;
    public const int DefaultRadiusM = 800;
    public const int MaxRadiusM = 2000;

    public async Task<IReadOnlyList<PublicLineSummaryResponse>> FindAsync(FindPublicLinesQuery query, CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(query.Q);
        if (query is { Lat: { } latitude, Lng: { } longitude })
        {
            return await FindNearbyAsync(latitude, longitude, query.RadiusM ?? DefaultRadiusM, term, cancellationToken);
        }

        var lines = await Lines(term)
            .OrderBy(l => l.Code)
            .ThenBy(l => l.Name)
            .ThenBy(l => l.Id)
            .Take(MaxResults)
            .ToListAsync(cancellationToken);
        var ids = lines.Select(l => l.Id).ToList();
        var directions = (await db.Routes
                .Where(r => r.Status == RouteStatus.Published && ids.Contains(r.LineId))
                .Select(r => new { r.LineId, r.Direction })
                .ToListAsync(cancellationToken))
            .ToLookup(r => r.LineId, r => new PublicLineDirectionResponse(r.Direction, null));
        return [.. lines.Select(line => line.ToSummary([.. directions[line.Id].OrderBy(d => d.Direction)]))];
    }

    public async Task<PublicLineDetailResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var line = await Lines(term: null).SingleOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (line is null)
        {
            return null;
        }

        var routes = await db.Routes
            .Where(r => r.LineId == id && r.Status == RouteStatus.Published)
            .Select(r => new { r.Id, r.Direction, r.Version, r.LengthM, r.DisplayGeometry })
            .ToListAsync(cancellationToken);
        var routeIds = routes.Select(r => r.Id).ToList();
        var landmarks = (await db.Landmarks
                .Where(l => routeIds.Contains(l.RouteId))
                .OrderBy(l => l.ProgressM)
                .ThenBy(l => l.Name)
                .Select(l => new { l.RouteId, l.Name, l.Geometry, l.ProgressM })
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.RouteId, l => new PublicLandmarkResponse(l.Name, GeoJsonGeometry.FromPoint(l.Geometry), l.ProgressM));

        return new PublicLineDetailResponse(
            line.Id,
            line.Code,
            line.Name,
            line.Color,
            line.CentralName,
            [.. routes
                .OrderBy(r => r.Direction)
                .Select(r => new PublicRouteResponse(
                    r.Direction,
                    r.Version,
                    r.LengthM,
                    GeoJsonGeometry.FromLineString(r.DisplayGeometry),
                    [.. landmarks[r.Id]]))],
            await fares.FaresOfAsync(id, cancellationToken));
    }

    public async Task<PublicFareQuoteResponse?> QuoteAsync(Guid id, PublicFareQuoteQuery query, CancellationToken cancellationToken) =>
        await Lines(term: null).AnyAsync(l => l.Id == id, cancellationToken)
            ? await fares.QuoteAsync(id, query, cancellationToken)
            : null;

    private async Task<IReadOnlyList<PublicLineSummaryResponse>> FindNearbyAsync(
        double latitude,
        double longitude,
        int radiusM,
        string? term,
        CancellationToken cancellationToken)
    {
        List<Guid>? matchingLines = null;
        if (term is not null)
        {
            matchingLines = await Lines(term)
                .OrderBy(l => l.Code)
                .ThenBy(l => l.Id)
                .Select(l => l.Id)
                .Take(MaxResults)
                .ToListAsync(cancellationToken);
            if (matchingLines.Count == 0)
            {
                return [];
            }
        }

        var nearby = await db.FindNearbyRoutesAsync(latitude, longitude, radiusM, MaxResults, matchingLines, cancellationToken);
        var byLine = nearby
            .GroupBy(r => r.LineId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .GroupBy(r => r.Direction)
                    .Select(direction => new PublicLineDirectionResponse(
                        direction.Key,
                        (int)Math.Round(direction.Min(r => r.DistanceM))))
                    .OrderBy(d => d.Direction)
                    .ToList());
        if (byLine.Count == 0)
        {
            return [];
        }

        var ids = byLine.Keys.ToList();
        var lines = await Lines(term: null).Where(l => ids.Contains(l.Id)).ToListAsync(cancellationToken);
        return [.. lines
            .Select(line => line.ToSummary(byLine[line.Id]))
            .OrderBy(line => line.Directions.Min(d => d.DistanceM))
            .ThenBy(line => line.Code, StringComparer.Ordinal)
            .ThenBy(line => line.Id)
            .Take(MaxResults)];
    }

    private IQueryable<VisibleLine> Lines(string? term)
    {
        var lines = db.Lines.Where(l => l.Active);
        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            lines = lines.Where(l => l.Code.ToLower().Contains(code) || l.Name.ToLower().Contains(term));
        }

        return from line in lines
               join tenant in db.Tenants on line.TenantId equals tenant.Id
               select new VisibleLine
               {
                   Id = line.Id,
                   Code = line.Code,
                   Name = line.Name,
                   Color = line.Color,
                   CentralName = tenant.Name,
               };
    }

    private sealed class VisibleLine
    {
        public Guid Id { get; init; }

        public string Code { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public string Color { get; init; } = string.Empty;

        public string CentralName { get; init; } = string.Empty;

        public PublicLineSummaryResponse ToSummary(IReadOnlyList<PublicLineDirectionResponse> directions) =>
            new(Id, Code, Name, Color, CentralName, directions);
    }
}
