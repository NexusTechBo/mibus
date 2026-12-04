using NetTopologySuite.Geometries;

namespace MiBus.Application.Tracking.Projection;

public interface IRouteProjector
{
    ProjectedRoute Create(LineString geometry, int lengthM);
}
