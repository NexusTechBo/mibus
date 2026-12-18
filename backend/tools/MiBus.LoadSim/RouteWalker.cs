using System.Collections.Concurrent;
using System.Net.Http.Json;

namespace MiBus.LoadSim;

internal sealed class RouteWalker
{
    private const double MetersPerDegree = 111_320;

    private readonly double[] _lat;
    private readonly double[] _lng;
    private readonly double[] _cumulative;
    private readonly IReadOnlyList<double[]> _coordinates;

    public RouteWalker(IReadOnlyList<double[]> coordinates)
    {
        if (coordinates.Count < 2)
        {
            throw new ArgumentException("La ruta necesita al menos dos puntos.", nameof(coordinates));
        }

        _coordinates = coordinates;
        _lng = [.. coordinates.Select(c => c[0])];
        _lat = [.. coordinates.Select(c => c[1])];
        _cumulative = new double[coordinates.Count];
        for (var i = 1; i < coordinates.Count; i++)
        {
            _cumulative[i] = _cumulative[i - 1] + Distance(i - 1, i);
        }
    }

    public double LengthM => _cumulative[^1];

    public RouteWalker Reversed() => new([.. _coordinates.Reverse()]);

    public bool IsMidRoute(double distanceM, double marginM)
    {
        var d = Clamp(distanceM);
        return d >= marginM && d <= LengthM - marginM;
    }

    public (double Lat, double Lng, double Heading) At(double distanceM, Random random, double noiseM, double offsetM = 0)
    {
        var d = Clamp(distanceM);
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

    private double Clamp(double distanceM) => Math.Clamp(distanceM, 0, LengthM);

    private double Distance(int from, int to)
    {
        var dy = (_lat[to] - _lat[from]) * MetersPerDegree;
        var dx = (_lng[to] - _lng[from]) * MetersPerDegree * Math.Cos(_lat[from] * Math.PI / 180);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}

internal sealed class LineRoutes(RouteWalker outbound, RouteWalker inbound)
{
    public const string Outbound = "Outbound";
    public const string Inbound = "Inbound";

    public RouteWalker For(string direction) => direction == Inbound ? inbound : outbound;

    public static string Opposite(string direction) => direction == Inbound ? Outbound : Inbound;

    public static LineRoutes From(IReadOnlyList<PublicRoute> routes)
    {
        var outbound = routes.FirstOrDefault(route => route.Direction == Outbound) is { } o ? new RouteWalker(o.Geometry.Coordinates) : null;
        var inbound = routes.FirstOrDefault(route => route.Direction == Inbound) is { } i ? new RouteWalker(i.Geometry.Coordinates) : null;
        return (outbound, inbound) switch
        {
            ({ } both, { } back) => new LineRoutes(both, back),
            ({ } only, null) => new LineRoutes(only, only.Reversed()),
            (null, { } only) => new LineRoutes(only.Reversed(), only),
            _ => throw new InvalidOperationException("La línea no tiene rutas publicadas."),
        };
    }
}

internal sealed class TripProgress(LineRoutes routes, string direction, double distanceM)
{
    public string Direction { get; private set; } = direction;

    public double DistanceM { get; private set; } = Math.Clamp(distanceM, 0, routes.For(direction).LengthM);

    public RouteWalker Route => routes.For(Direction);

    public bool AtTerminal => DistanceM >= Route.LengthM;

    public string NextDirection => LineRoutes.Opposite(Direction);

    public void Advance(double meters) => DistanceM = Math.Min(Route.LengthM, DistanceM + meters);

    public void StartNextTrip()
    {
        Direction = NextDirection;
        DistanceM = 0;
    }
}

internal sealed class RouteCatalog(HttpClient http)
{
    private readonly ConcurrentDictionary<Guid, Lazy<Task<LineRoutes>>> _routes = new();

    public Task<LineRoutes> GetAsync(Guid lineId, CancellationToken cancellationToken) =>
        _routes.GetOrAdd(lineId, id => new Lazy<Task<LineRoutes>>(() => LoadAsync(id, cancellationToken))).Value;

    private async Task<LineRoutes> LoadAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var line = await http.GetFromJsonAsync<PublicLine>($"/public/lines/{lineId}", cancellationToken)
            ?? throw new InvalidOperationException($"La línea {lineId} no devolvió rutas.");
        return LineRoutes.From(line.Routes);
    }
}
