namespace MiBus.Application.Tracking.Projection;

public readonly record struct ProjectionWindow(double FromM, double ToM);

public readonly record struct RouteProjection(double ProgressM, double OffRouteM);

public abstract class ProjectedRoute
{
    private readonly double[] _x;
    private readonly double[] _y;
    private readonly double[] _cumulative;
    private readonly double _scale;

    protected ProjectedRoute(double[] x, double[] y, int lengthM)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        if (x.Length < 2 || x.Length != y.Length)
        {
            throw new ArgumentException("La ruta necesita al menos dos puntos.", nameof(x));
        }

        _x = x;
        _y = y;
        _cumulative = new double[x.Length];
        for (var i = 1; i < x.Length; i++)
        {
            _cumulative[i] = _cumulative[i - 1] + Math.Sqrt(Square(x[i] - x[i - 1]) + Square(y[i] - y[i - 1]));
        }

        LengthM = lengthM;
        _scale = ComputedLengthM > 0 && lengthM > 0 ? lengthM / ComputedLengthM : 1;
    }

    public int LengthM { get; }

    public double ComputedLengthM => _cumulative[^1];

    public RouteProjection Project(double lat, double lng, ProjectionWindow? window = null)
    {
        var (px, py) = ToPlane(lat, lng);
        var total = ComputedLengthM;
        var from = 0d;
        var to = total;
        var firstSegment = 0;
        var lastSegment = _x.Length - 2;
        if (window is { } range)
        {
            from = Math.Clamp(Math.Min(range.FromM, range.ToM) / _scale, 0, total);
            to = Math.Clamp(Math.Max(range.FromM, range.ToM) / _scale, 0, total);
            firstSegment = FirstSegmentReaching(from);
            lastSegment = LastSegmentStartingBefore(to);
        }

        var bestDistanceSquared = double.PositiveInfinity;
        var bestMeasure = from;
        for (var k = firstSegment; k <= lastSegment; k++)
        {
            var start = _cumulative[k];
            var length = _cumulative[k + 1] - start;
            var dx = _x[k + 1] - _x[k];
            var dy = _y[k + 1] - _y[k];
            var minT = 0d;
            var maxT = 1d;
            if (window is not null && length > 0)
            {
                minT = Math.Max(0, (from - start) / length);
                maxT = Math.Min(1, (to - start) / length);
                if (minT > maxT)
                {
                    continue;
                }
            }

            var t = length > 0 ? Math.Clamp((((px - _x[k]) * dx) + ((py - _y[k]) * dy)) / (length * length), minT, maxT) : 0;
            var distanceSquared = Square(_x[k] + (t * dx) - px) + Square(_y[k] + (t * dy) - py);
            if (distanceSquared < bestDistanceSquared)
            {
                bestDistanceSquared = distanceSquared;
                bestMeasure = start + (t * length);
            }
        }

        return new RouteProjection(bestMeasure * _scale, Math.Sqrt(bestDistanceSquared));
    }

    protected abstract (double X, double Y) ToPlane(double lat, double lng);

    private int FirstSegmentReaching(double measure)
    {
        var index = Array.BinarySearch(_cumulative, 1, _cumulative.Length - 1, measure);
        var vertex = index >= 0 ? index : ~index;
        return Math.Clamp(vertex - 1, 0, _x.Length - 2);
    }

    private int LastSegmentStartingBefore(double measure)
    {
        var index = Array.BinarySearch(_cumulative, 0, _cumulative.Length, measure);
        var segment = index >= 0 ? index : ~index - 1;
        return Math.Clamp(segment, 0, _x.Length - 2);
    }

    private static double Square(double value) => value * value;
}
