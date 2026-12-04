using MiBus.Application.Tracking.Projection;
using NetTopologySuite.Geometries;

namespace MiBus.Infrastructure.Geography;

internal sealed class Utm19SRouteProjector : IRouteProjector
{
    public ProjectedRoute Create(LineString geometry, int lengthM)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var count = geometry.NumPoints;
        var x = new double[count];
        var y = new double[count];
        for (var i = 0; i < count; i++)
        {
            var coordinate = geometry.GetCoordinateN(i);
            (x[i], y[i]) = Utm19S.ToUtm.Transform(coordinate.X, coordinate.Y);
        }

        return new Utm19SProjectedRoute(x, y, lengthM);
    }

    private sealed class Utm19SProjectedRoute(double[] x, double[] y, int lengthM) : ProjectedRoute(x, y, lengthM)
    {
        protected override (double X, double Y) ToPlane(double lat, double lng) => Utm19S.ToUtm.Transform(lng, lat);
    }
}
