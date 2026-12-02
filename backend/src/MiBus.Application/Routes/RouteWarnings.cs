using System.Globalization;
using MiBus.Application.Geography;
using MiBus.Domain;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Routes;

public static class RouteWarningCodes
{
    public const string SelfIntersection = "self-intersection";
    public const string EndpointsApart = "endpoints-apart";
}

public sealed class RouteWarnings(IRouteGeometryCalculator calculator)
{
    public const int MaxEndpointGapM = 500;

    public IReadOnlyList<RouteWarning> For(Direction direction, LineString route, LineString? opposite)
    {
        var warnings = new List<RouteWarning>();
        if (!route.IsSimple)
        {
            warnings.Add(new RouteWarning(
                RouteWarningCodes.SelfIntersection,
                "El recorrido se cruza consigo mismo. Es normal en rutas tipo raqueta; revise que no sea un error de trazado."));
        }

        if (opposite is null)
        {
            return warnings;
        }

        var (outbound, inbound) = direction == Direction.Outbound ? (route, opposite) : (opposite, route);
        AddGap(warnings, outbound.StartPoint, inbound.EndPoint, "El inicio de la ida está a {0} m del final de la vuelta.");
        AddGap(warnings, outbound.EndPoint, inbound.StartPoint, "El final de la ida está a {0} m del inicio de la vuelta.");
        return warnings;
    }

    private void AddGap(List<RouteWarning> warnings, Point from, Point to, string message)
    {
        var gap = calculator.DistanceM(from, to);
        if (gap > MaxEndpointGapM)
        {
            warnings.Add(new RouteWarning(
                RouteWarningCodes.EndpointsApart,
                string.Format(CultureInfo.InvariantCulture, message, Math.Round(gap).ToString("0", CultureInfo.InvariantCulture))));
        }
    }
}
