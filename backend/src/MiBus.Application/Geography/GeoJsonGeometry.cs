using MiBus.Domain.Routes;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Geography;

public static class GeoJsonGeometry
{
    public static GeometryFactory Factory { get; } = new(new PrecisionModel(), RouteGeometry.Srid);

    public static IReadOnlyList<double[]>? PositionsOf(LineStringInput? input) => input?.Type switch
    {
        GeoJsonLineStringInputType.LineString => input.Coordinates,
        GeoJsonLineStringInputType.Feature => input.Geometry?.Coordinates,
        _ => null,
    };

    public static bool IsValidPosition(double[]? position) =>
        position is { Length: 2 or 3 }
        && double.IsFinite(position[0]) && double.IsFinite(position[1])
        && position[0] is >= -180 and <= 180
        && position[1] is >= -90 and <= 90;

    public static Coordinate ToCoordinate(double[] position) => new(position[0], position[1]);

    public static LineString ToLineString(IEnumerable<Coordinate> coordinates) =>
        Factory.CreateLineString([.. coordinates.Select(coordinate => coordinate.Copy())]);

    public static Point ToPoint(PointGeometry point) => Factory.CreatePoint(ToCoordinate(point.Coordinates));

    public static Polygon ToPolygon(PolygonGeometry polygon)
    {
        var rings = polygon.Coordinates
            .Select(ring => Factory.CreateLinearRing([.. ring.Select(ToCoordinate)]))
            .ToList();
        return rings.Count == 0 ? Factory.CreatePolygon() : Factory.CreatePolygon(rings[0], [.. rings.Skip(1)]);
    }

    public static LineStringGeometry FromLineString(LineString line) =>
        new(GeoJsonLineStringType.LineString, Positions(line.Coordinates));

    public static PointGeometry FromPoint(Point point) => new(GeoJsonPointType.Point, [point.X, point.Y]);

    public static PolygonGeometry FromPolygon(Polygon polygon) =>
        new(GeoJsonPolygonType.Polygon, [Positions(polygon.ExteriorRing.Coordinates), .. polygon.InteriorRings.Select(ring => Positions(ring.Coordinates))]);

    private static double[][] Positions(Coordinate[] coordinates) =>
        [.. coordinates.Select(coordinate => new[] { coordinate.X, coordinate.Y })];
}
