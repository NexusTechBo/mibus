using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using MiBus.Application.Geography;
using MiBus.Domain.Routes;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Routes;

public sealed record RoutePlan(RoutePath Path, IReadOnlyList<LandmarkPlacement> Landmarks);

public sealed class RoutePlanner(IRouteGeometryCalculator calculator, IOptions<ServiceAreaOptions> serviceArea)
{
    public const int MinVertices = 2;
    public const int MaxVertices = 5000;
    public const int MinLengthM = 500;
    public const int MaxLengthM = 100_000;
    public const int MaxJumpM = 1000;
    public const int MaxLandmarkDistanceM = 150;

    private const string GeometryField = "geometry";

    public RoutePlan Plan(LineStringInput? geometry, IReadOnlyList<RouteLandmarkInput>? landmarks)
    {
        var (line, sourceIndexes) = ReadLine(geometry);
        var measurement = calculator.Measure(line);
        EnsureShape(measurement, sourceIndexes);
        var path = new RoutePath(line, measurement.DisplayGeometry, measurement.LengthM);
        return new RoutePlan(path, PlaceLandmarks(line, landmarks ?? []));
    }

    private (LineString Line, List<int> SourceIndexes) ReadLine(LineStringInput? geometry)
    {
        var positions = GeoJsonGeometry.PositionsOf(geometry)
            ?? throw RequestFailure(GeometryField, "Envíe el recorrido como GeoJSON LineString o un Feature con un LineString.");
        if (positions.Count > MaxVertices)
        {
            throw RequestFailure(GeometryField, $"La ruta puede tener como máximo {MaxVertices} puntos.");
        }

        var area = serviceArea.Value;
        var failures = new List<ValidationFailure>();
        var coordinates = new List<Coordinate>(positions.Count);
        var sourceIndexes = new List<int>(positions.Count);
        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            if (!GeoJsonGeometry.IsValidPosition(position))
            {
                failures.Add(new ValidationFailure(PositionField(index), $"El punto {index + 1} de la ruta no es una posición [lng, lat] válida."));
                continue;
            }

            if (!area.Contains(position[0], position[1]))
            {
                failures.Add(new ValidationFailure(PositionField(index), $"El punto {index + 1} de la ruta está fuera del área de servicio."));
                continue;
            }

            var coordinate = GeoJsonGeometry.ToCoordinate(position);
            if (coordinates.Count > 0 && coordinates[^1].Equals2D(coordinate))
            {
                continue;
            }

            coordinates.Add(coordinate);
            sourceIndexes.Add(index);
        }

        if (failures.Count > 0)
        {
            throw new ValidationException(failures.Take(20));
        }

        if (coordinates.Count < MinVertices)
        {
            throw RequestFailure(GeometryField, "La ruta necesita al menos 2 puntos distintos.");
        }

        return (GeoJsonGeometry.ToLineString(coordinates), sourceIndexes);
    }

    private static void EnsureShape(RouteMeasurement measurement, List<int> sourceIndexes)
    {
        var jump = measurement.LongestSegment;
        if (jump.LengthM > MaxJumpM)
        {
            var from = sourceIndexes[jump.FromIndex];
            var to = sourceIndexes[jump.FromIndex + 1];
            throw RequestFailure(
                PositionField(to),
                $"Hay un salto de {Meters(jump.LengthM)} m entre los puntos {from + 1} y {to + 1} de la ruta; " +
                $"el máximo es {MaxJumpM} m. Agregue puntos intermedios siguiendo las calles.");
        }

        if (measurement.LengthM < MinLengthM)
        {
            throw RequestFailure(GeometryField, $"La ruta mide {measurement.LengthM} m; debe medir al menos {MinLengthM} m.");
        }

        if (measurement.LengthM > MaxLengthM)
        {
            throw RequestFailure(GeometryField, $"La ruta mide {measurement.LengthM} m; no puede medir más de {MaxLengthM / 1000} km.");
        }
    }

    private List<LandmarkPlacement> PlaceLandmarks(LineString line, IReadOnlyList<RouteLandmarkInput> landmarks)
    {
        if (landmarks.Count == 0)
        {
            return [];
        }

        if (landmarks.Count > Route.MaxLandmarks)
        {
            throw RequestFailure("landmarks", $"Una ruta puede tener como máximo {Route.MaxLandmarks} puntos de referencia.");
        }

        var failures = new List<ValidationFailure>();
        var points = new List<Point>(landmarks.Count);
        for (var index = 0; index < landmarks.Count; index++)
        {
            var coordinates = landmarks[index].Point?.Coordinates;
            if (!GeoJsonGeometry.IsValidPosition(coordinates))
            {
                failures.Add(new ValidationFailure($"landmarks[{index}].point", "La ubicación del punto de referencia no es una posición [lng, lat] válida."));
                continue;
            }

            points.Add(GeoJsonGeometry.ToPoint(landmarks[index].Point));
        }

        if (failures.Count > 0)
        {
            throw new ValidationException(failures);
        }

        var locations = calculator.Locate(line, points);
        var placements = new List<LandmarkPlacement>(landmarks.Count);
        for (var index = 0; index < landmarks.Count; index++)
        {
            var location = locations[index];
            if (location.DistanceM > MaxLandmarkDistanceM && location.NearestDistanceM <= MaxLandmarkDistanceM)
            {
                failures.Add(new ValidationFailure(
                    $"landmarks[{index}].point",
                    $"El punto de referencia «{landmarks[index].Name?.Trim()}» queda antes que el punto anterior en el recorrido; " +
                    "envíe los puntos de referencia en el orden del recorrido."));
                continue;
            }

            if (location.DistanceM > MaxLandmarkDistanceM)
            {
                failures.Add(new ValidationFailure(
                    $"landmarks[{index}].point",
                    $"El punto de referencia «{landmarks[index].Name?.Trim()}» está a {Meters(location.DistanceM)} m de la ruta; " +
                    $"debe estar a {MaxLandmarkDistanceM} m o menos."));
                continue;
            }

            placements.Add(new LandmarkPlacement(landmarks[index].Name, points[index], location.ProgressM));
        }

        return failures.Count > 0 ? throw new ValidationException(failures) : placements;
    }

    private static string PositionField(int index) => $"geometry.coordinates[{index}]";

    private static string Meters(double meters) => Math.Round(meters).ToString("0", CultureInfo.InvariantCulture);

    private static ValidationException RequestFailure(string field, string message) =>
        new([new ValidationFailure(field, message)]);
}
