using MiBus.Application.Geography;
using NetTopologySuite.Geometries;

namespace MiBus.Infrastructure.Geography;

internal sealed class ProjNetZoneGeometryCalculator : IZoneGeometryCalculator
{
    public double AreaM2(Geometry geometry) => geometry.IsEmpty ? 0 : Utm19S.ToMetric(geometry).Area;
}
