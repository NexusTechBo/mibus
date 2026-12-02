using MiBus.Application.Geography;
using NetTopologySuite.Geometries;
using NetTopologySuite.LinearReferencing;
using NetTopologySuite.Simplify;
using ProjNet.CoordinateSystems;
using ProjNet.CoordinateSystems.Transformations;

namespace MiBus.Infrastructure.Geography;

internal sealed class ProjNetRouteGeometryCalculator : IRouteGeometryCalculator
{
    public const int MetricSrid = 32719;
    public const double DisplayToleranceM = 5;
    public const int DisplayDecimals = 6;
    public const double FloorSlackM = 0.01;

    private static readonly GeometryFactory MetricFactory = new(new PrecisionModel(), MetricSrid);
    private static readonly MathTransform ToUtm = CreateTransform(toUtm: true);
    private static readonly MathTransform FromUtm = CreateTransform(toUtm: false);

    public RouteMeasurement Measure(LineString route)
    {
        var metric = ToMetric(route);
        var longest = new RouteSegment(0, 0);
        for (var index = 0; index < metric.NumPoints - 1; index++)
        {
            var length = metric.GetCoordinateN(index).Distance(metric.GetCoordinateN(index + 1));
            if (length > longest.LengthM)
            {
                longest = new RouteSegment(index, length);
            }
        }

        return new RouteMeasurement((int)Math.Round(metric.Length), ToDisplay(metric, route), longest);
    }

    public IReadOnlyList<RoutePointLocation> Locate(LineString route, IReadOnlyList<Point> points)
    {
        var metric = ToMetric(route);
        var indexed = new LengthIndexedLine(metric);
        var locations = new List<RoutePointLocation>(points.Count);
        var floor = 0d;
        foreach (var point in points)
        {
            var coordinate = Project(point.Coordinate, ToUtm);
            var nearest = indexed.ExtractPoint(indexed.Project(coordinate)).Distance(coordinate);
            var index = Math.Clamp(indexed.IndexOfAfter(coordinate, floor > 0 ? floor - FloorSlackM : -1), floor, metric.Length);
            var distance = indexed.ExtractPoint(index).Distance(coordinate);
            locations.Add(new RoutePointLocation((int)Math.Round(index), distance, nearest));
            floor = index;
        }

        return locations;
    }

    public double DistanceM(Point from, Point to) =>
        Project(from.Coordinate, ToUtm).Distance(Project(to.Coordinate, ToUtm));

    private static LineString ToMetric(LineString route) =>
        MetricFactory.CreateLineString([.. route.Coordinates.Select(coordinate => Project(coordinate, ToUtm))]);

    private static LineString ToDisplay(LineString metric, LineString original)
    {
        var simplified = DouglasPeuckerSimplifier.Simplify(metric, DisplayToleranceM) as LineString ?? metric;
        var coordinates = new List<Coordinate>(simplified.NumPoints);
        foreach (var coordinate in simplified.Coordinates)
        {
            var geographic = Project(coordinate, FromUtm);
            var rounded = new Coordinate(
                Math.Round(geographic.X, DisplayDecimals, MidpointRounding.AwayFromZero),
                Math.Round(geographic.Y, DisplayDecimals, MidpointRounding.AwayFromZero));
            if (coordinates.Count == 0 || !coordinates[^1].Equals2D(rounded))
            {
                coordinates.Add(rounded);
            }
        }

        if (coordinates.Count < 2)
        {
            coordinates = [.. original.Coordinates.Select(c => new Coordinate(
                Math.Round(c.X, DisplayDecimals, MidpointRounding.AwayFromZero),
                Math.Round(c.Y, DisplayDecimals, MidpointRounding.AwayFromZero)))];
        }

        return original.Factory.CreateLineString([.. coordinates]);
    }

    private static Coordinate Project(Coordinate coordinate, MathTransform transform)
    {
        var (x, y) = transform.Transform(coordinate.X, coordinate.Y);
        return new Coordinate(x, y);
    }

    private static MathTransform CreateTransform(bool toUtm)
    {
        var geographic = GeographicCoordinateSystem.WGS84;
        var utm = ProjectedCoordinateSystem.WGS84_UTM(19, false);
        var factory = new CoordinateTransformationFactory();
        return (toUtm
                ? factory.CreateFromCoordinateSystems(geographic, utm)
                : factory.CreateFromCoordinateSystems(utm, geographic))
            .MathTransform;
    }
}
