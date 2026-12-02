using MiBus.Domain.Common;
using NetTopologySuite.Geometries;

namespace MiBus.Domain.Routes;

public sealed record RoutePath
{
    public RoutePath(LineString geometry, LineString displayGeometry, int lengthM)
    {
        Geometry = RouteGeometry.EnsureLineString(geometry, "La geometría de la ruta no es válida.");
        DisplayGeometry = RouteGeometry.EnsureLineString(displayGeometry, "La geometría simplificada de la ruta no es válida.");
        LengthM = lengthM > 0 ? lengthM : throw new DomainException("La longitud de la ruta debe ser mayor a cero.");
    }

    public LineString Geometry { get; }

    public LineString DisplayGeometry { get; }

    public int LengthM { get; }
}

public sealed record LandmarkPlacement
{
    public LandmarkPlacement(string name, Point point, int progressM)
    {
        Name = DomainText.RequiredName(name, RouteLandmark.NameMaxLength, "el nombre del punto de referencia");
        Point = RouteGeometry.EnsurePoint(point);
        ProgressM = progressM >= 0 ? progressM : throw new DomainException("El avance del punto de referencia no es válido.");
    }

    public string Name { get; }

    public Point Point { get; }

    public int ProgressM { get; }
}

public static class RouteGeometry
{
    public const int Srid = 4326;

    public static LineString EnsureLineString(LineString? geometry, string message) =>
        geometry is { IsEmpty: false, SRID: Srid, NumPoints: >= 2 } ? geometry : throw new DomainException(message);

    public static Point EnsurePoint(Point? point) =>
        point is { IsEmpty: false, SRID: Srid } ? point : throw new DomainException("La ubicación del punto de referencia no es válida.");
}
