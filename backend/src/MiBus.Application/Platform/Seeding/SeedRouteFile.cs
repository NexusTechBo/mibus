using System.Text.Json;
using MiBus.Application.Geography;
using MiBus.Application.Routes;
using MiBus.Domain;

namespace MiBus.Application.Platform.Seeding;

internal sealed record SeedRouteFile(Direction Direction, LineStringInput Geometry, IReadOnlyList<RouteLandmarkInput> Landmarks)
{
    public static SeedRouteFile Load(string resourceName)
    {
        using var stream = typeof(SeedRouteFile).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"No se encontró el recurso del seed {resourceName}.");
        using var document = JsonDocument.Parse(stream);

        Direction? direction = null;
        IReadOnlyList<double[]>? line = null;
        var landmarks = new List<RouteLandmarkInput>();
        foreach (var feature in document.RootElement.GetProperty("features").EnumerateArray())
        {
            var geometry = feature.GetProperty("geometry");
            var coordinates = geometry.GetProperty("coordinates");
            switch (geometry.GetProperty("type").GetString())
            {
                case "LineString":
                    line = [.. coordinates.EnumerateArray().Select(Position)];
                    direction = Enum.Parse<Direction>(feature.GetProperty("properties").GetProperty("direction").GetString()!);
                    break;
                case "Point":
                    landmarks.Add(new RouteLandmarkInput(
                        feature.GetProperty("properties").GetProperty("name").GetString()!,
                        new PointGeometry(GeoJsonPointType.Point, Position(coordinates))));
                    break;
            }
        }

        return direction is { } routeDirection && line is not null
            ? new SeedRouteFile(routeDirection, new LineStringInput(GeoJsonLineStringInputType.LineString, line), landmarks)
            : throw new InvalidOperationException($"El recurso {resourceName} no tiene un LineString con su sentido.");
    }

    private static double[] Position(JsonElement position) => [.. position.EnumerateArray().Select(value => value.GetDouble())];
}
