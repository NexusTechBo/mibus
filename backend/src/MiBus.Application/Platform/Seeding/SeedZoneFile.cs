using System.Text.Json;
using MiBus.Application.Geography;

namespace MiBus.Application.Platform.Seeding;

internal sealed record SeedZone(Guid Id, string Name, PolygonGeometry Geometry);

internal static class SeedZoneFile
{
    public static IReadOnlyList<SeedZone> Load(string resourceName)
    {
        using var stream = typeof(SeedZoneFile).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"No se encontró el recurso del seed {resourceName}.");
        using var document = JsonDocument.Parse(stream);

        var zones = new List<SeedZone>();
        foreach (var feature in document.RootElement.GetProperty("features").EnumerateArray())
        {
            var properties = feature.GetProperty("properties");
            var rings = feature.GetProperty("geometry").GetProperty("coordinates").EnumerateArray()
                .Select(ring => (IReadOnlyList<double[]>)[.. ring.EnumerateArray().Select(Position)])
                .ToList();
            zones.Add(new SeedZone(
                properties.GetProperty("id").GetGuid(),
                properties.GetProperty("name").GetString()!,
                new PolygonGeometry(GeoJsonPolygonType.Polygon, rings)));
        }

        return zones.Count > 0 ? zones : throw new InvalidOperationException($"El recurso {resourceName} no tiene zonas.");
    }

    private static double[] Position(JsonElement position) => [.. position.EnumerateArray().Select(value => value.GetDouble())];
}
