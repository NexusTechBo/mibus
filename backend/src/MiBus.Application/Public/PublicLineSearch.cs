using MiBus.Application.Common;
using MiBus.Domain.Routes;

namespace MiBus.Application.Public;

public static class PublicLineSearch
{
    public static IQueryable<PublicLineRow> Matching(IPublicDbContext db, string searchTerm)
    {
        ArgumentNullException.ThrowIfNull(db);
        var term = RequestErrors.SearchTerm(searchTerm) ?? throw new ArgumentException("La búsqueda no puede estar vacía.", nameof(searchTerm));
        var code = RequestErrors.CompactCode(term);
        return db.Lines.Where(line =>
            line.Active
            && (line.Code.ToLower().Contains(code)
                || line.Name.ToLower().Contains(term)
                || db.Routes.Any(route =>
                    route.LineId == line.Id
                    && route.Status == RouteStatus.Published
                    && db.Landmarks.Any(landmark => landmark.RouteId == route.Id && landmark.Name.ToLower().Contains(term)))));
    }
}
