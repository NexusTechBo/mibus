using System.Collections.Concurrent;
using System.Net.Http.Json;

namespace MiBus.LoadSim;

internal sealed class RouteWalker
{
    private const double MetersPerDegree = 111_320;

    private readonly double[] _lat;
    private readonly double[] _lng;
    private readonly double[] _cumulative;

    public RouteWalker(IReadOnlyList<double[]> coordinates)
    {
        if (coordinates.Count < 2)
        {
            throw new ArgumentException("La ruta necesita al menos dos puntos.", nameof(coordinates));
        }

        _lng = [.. coordinates.Select(c => c[0])];
        _lat = [.. coordinates.Select(c => c[1])];
        _cumulative = new double[coordinates.Count];
        for (var i = 1; i < coordinates.Count; i++)
        {
            _cumulative[i] = _cumulative[i - 1] + Distance(i - 1, i);
        }
    }

    public double LengthM => _cumulative[^1];

    public bool IsMidRoute(double distanceM, double marginM)
    {
        var d = Wrap(distanceM);
        return d >= marginM && d <= LengthM - marginM;
    }

    public (double Lat, double Lng, double Heading) At(double distanceM, Random random, double noiseM, double offsetM = 0)
    {
        var d = Wrap(distanceM);
        var segment = Array.BinarySearch(_cumulative, d);
        segment = segment >= 0 ? Math.Min(segment, _cumulative.Length - 2) : Math.Max(0, ~segment - 1);
        var length = _cumulative[segment + 1] - _cumulative[segment];
        var t = length > 0 ? (d - _cumulative[segment]) / length : 0;
        var lat = _lat[segment] + ((_lat[segment + 1] - _lat[segment]) * t);
        var lng = _lng[segment] + ((_lng[segment + 1] - _lng[segment]) * t);
        var north = (random.NextDouble() * 2 - 1) * noiseM;
        var east = (random.NextDouble() * 2 - 1) * noiseM;
        lat += north / MetersPerDegree;
        lng += east / (MetersPerDegree * Math.Cos(lat * Math.PI / 180));
        var dy = _lat[segment + 1] - _lat[segment];
        var dx = (_lng[segment + 1] - _lng[segment]) * Math.Cos(lat * Math.PI / 180);
        var heading = ((Math.Atan2(dx, dy) * 180 / Math.PI) + 360) % 360;
        if (offsetM != 0)
        {
            var radians = heading * Math.PI / 180;
            lat += -offsetM * Math.Sin(radians) / MetersPerDegree;
            lng += offsetM * Math.Cos(radians) / (MetersPerDegree * Math.Cos(lat * Math.PI / 180));
        }

        return (lat, lng, heading);
    }

    private double Wrap(double distanceM) => ((distanceM % LengthM) + LengthM) % LengthM;

    private double Distance(int from, int to)
    {
        var dy = (_lat[to] - _lat[from]) * MetersPerDegree;
        var dx = (_lng[to] - _lng[from]) * MetersPerDegree * Math.Cos(_lat[from] * Math.PI / 180);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}

internal sealed class RouteCatalog(HttpClient http)
{
    private readonly ConcurrentDictionary<Guid, Lazy<Task<RouteWalker>>> _routes = new();

    public Task<RouteWalker> GetAsync(Guid lineId, CancellationToken cancellationToken) =>
        _routes.GetOrAdd(lineId, id => new Lazy<Task<RouteWalker>>(() => LoadAsync(id, cancellationToken))).Value;

    private async Task<RouteWalker> LoadAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var line = await http.GetFromJsonAsync<PublicLine>($"/public/lines/{lineId}", cancellationToken)
            ?? throw new InvalidOperationException($"La línea {lineId} no devolvió rutas.");
        var outbound = line.Routes.FirstOrDefault(route => route.Direction == "Outbound") ?? line.Routes[0];
        return new RouteWalker(outbound.Geometry.Coordinates);
    }
}
