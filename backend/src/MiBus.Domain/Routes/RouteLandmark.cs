using MiBus.Domain.Common;
using NetTopologySuite.Geometries;

namespace MiBus.Domain.Routes;

public sealed class RouteLandmark : Entity, ITenantOwned
{
    public const int NameMaxLength = 120;

    private RouteLandmark()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid RouteId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public Point Geometry { get; private set; } = null!;

    public int ProgressM { get; private set; }

    internal static RouteLandmark Place(Route route, LandmarkPlacement placement) => new()
    {
        TenantId = route.TenantId,
        RouteId = route.Id,
        Name = placement.Name,
        Geometry = placement.Point,
        ProgressM = placement.ProgressM,
    };

    internal LandmarkPlacement ToPlacement() => new(Name, (Point)Geometry.Copy(), ProgressM);
}
