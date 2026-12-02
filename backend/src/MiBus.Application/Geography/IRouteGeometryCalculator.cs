using NetTopologySuite.Geometries;

namespace MiBus.Application.Geography;

public interface IRouteGeometryCalculator
{
    RouteMeasurement Measure(LineString route);

    IReadOnlyList<RoutePointLocation> Locate(LineString route, IReadOnlyList<Point> points);

    double DistanceM(Point from, Point to);
}

public sealed record RouteMeasurement(int LengthM, LineString DisplayGeometry, RouteSegment LongestSegment);

public readonly record struct RouteSegment(int FromIndex, double LengthM);

public readonly record struct RoutePointLocation(int ProgressM, double DistanceM, double NearestDistanceM);
