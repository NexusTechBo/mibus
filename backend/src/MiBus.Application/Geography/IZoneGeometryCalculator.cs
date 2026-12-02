using NetTopologySuite.Geometries;

namespace MiBus.Application.Geography;

public interface IZoneGeometryCalculator
{
    double AreaM2(Geometry geometry);
}
