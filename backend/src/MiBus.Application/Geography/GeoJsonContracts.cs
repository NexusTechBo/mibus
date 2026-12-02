using System.ComponentModel;

namespace MiBus.Application.Geography;

public enum GeoJsonLineStringType
{
    LineString,
}

public enum GeoJsonPointType
{
    Point,
}

public enum GeoJsonPolygonType
{
    Polygon,
}

public enum GeoJsonLineStringInputType
{
    LineString,

    Feature,
}

[Description("Geometría GeoJSON LineString (RFC 7946). Cada posición es [lng, lat] en WGS 84 (EPSG:4326).")]
public sealed record LineStringGeometry(GeoJsonLineStringType Type, IReadOnlyList<double[]> Coordinates);

[Description("Geometría GeoJSON Point (RFC 7946). La posición es [lng, lat] en WGS 84 (EPSG:4326).")]
public sealed record PointGeometry(GeoJsonPointType Type, double[] Coordinates);

[Description(
    "Geometría GeoJSON Polygon (RFC 7946) sin huecos: un solo anillo exterior cerrado (el primer y el último punto son iguales). " +
    "Cada posición es [lng, lat] en WGS 84 (EPSG:4326).")]
public sealed record PolygonGeometry(GeoJsonPolygonType Type, IReadOnlyList<IReadOnlyList<double[]>> Coordinates);

[Description(
    "GeoJSON de una línea: un LineString (type = LineString, coordinates) o un Feature cuya geometry es un LineString " +
    "(type = Feature, geometry). Las propiedades del Feature se ignoran.")]
public sealed record LineStringInput(
    GeoJsonLineStringInputType Type,
    IReadOnlyList<double[]>? Coordinates = null,
    LineStringGeometry? Geometry = null);
