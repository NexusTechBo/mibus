using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using MiBus.Application.Geography;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Zones;

public sealed record ZoneShape(Polygon Geometry, int AreaM2);

public sealed class ZonePlanner(IZoneGeometryCalculator calculator, IOptions<ServiceAreaOptions> serviceArea)
{
    public const int MinVertices = 3;
    public const int MaxVertices = 2000;
    public const int MinAreaM2 = 10_000;
    public const long MaxAreaM2 = 1_000_000_000;

    private const string GeometryField = "geometry";

    public ZoneShape Plan(PolygonGeometry? geometry)
    {
        var ring = ReadRing(geometry);
        var polygon = GeoJsonGeometry.ToPolygon(ring);
        if (!polygon.IsValid)
        {
            throw RequestFailure(GeometryField, "El límite de la zona se cruza consigo mismo. Dibuje un polígono sin cruces.");
        }

        if (!polygon.Shell.IsCCW)
        {
            polygon = (Polygon)polygon.Reverse();
        }

        var area = calculator.AreaM2(polygon);
        if (area < MinAreaM2)
        {
            throw RequestFailure(GeometryField, $"La zona mide {Square(area)} m²; debe medir al menos 1 hectárea (10.000 m²).");
        }

        if (area > MaxAreaM2)
        {
            throw RequestFailure(GeometryField, $"La zona mide {Square(area / 1_000_000)} km²; no puede medir más de {MaxAreaM2 / 1_000_000} km².");
        }

        return new ZoneShape(polygon, (int)Math.Round(area));
    }

    private List<Coordinate> ReadRing(PolygonGeometry? geometry)
    {
        if (geometry is not { Type: GeoJsonPolygonType.Polygon, Coordinates: { } rings })
        {
            throw RequestFailure(GeometryField, "Envíe el límite de la zona como GeoJSON Polygon.");
        }

        if (rings.Count != 1 || rings[0] is null)
        {
            throw RequestFailure(GeometryField, "La zona debe ser un solo polígono sin huecos (un anillo exterior).");
        }

        var positions = rings[0];
        if (positions.Count > MaxVertices + 1)
        {
            throw RequestFailure(GeometryField, $"El límite de la zona puede tener como máximo {MaxVertices} puntos.");
        }

        var area = serviceArea.Value;
        var failures = new List<ValidationFailure>();
        var coordinates = new List<Coordinate>(positions.Count + 1);
        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            if (!GeoJsonGeometry.IsValidPosition(position))
            {
                failures.Add(new ValidationFailure(PositionField(index), $"El punto {index + 1} de la zona no es una posición [lng, lat] válida."));
                continue;
            }

            if (!area.Contains(position[0], position[1]))
            {
                failures.Add(new ValidationFailure(PositionField(index), $"El punto {index + 1} de la zona está fuera del área de servicio."));
                continue;
            }

            var coordinate = GeoJsonGeometry.ToCoordinate(position);
            if (coordinates.Count == 0 || !coordinates[^1].Equals2D(coordinate))
            {
                coordinates.Add(coordinate);
            }
        }

        if (failures.Count > 0)
        {
            throw new ValidationException(failures.Take(20));
        }

        if (coordinates.Count > 1 && coordinates[^1].Equals2D(coordinates[0]))
        {
            coordinates.RemoveAt(coordinates.Count - 1);
        }

        if (coordinates.Count < MinVertices)
        {
            throw RequestFailure(GeometryField, "La zona necesita al menos 3 puntos distintos.");
        }

        coordinates.Add(coordinates[0].Copy());
        return coordinates;
    }

    private static string PositionField(int index) => $"geometry.coordinates[0][{index}]";

    private static string Square(double value) => Math.Round(value).ToString("0", CultureInfo.InvariantCulture);

    private static ValidationException RequestFailure(string field, string message) =>
        new([new ValidationFailure(field, message)]);
}
