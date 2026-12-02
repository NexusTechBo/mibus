using MiBus.Domain;
using MiBus.Domain.Fares;
using MiBus.Domain.Routes;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Public;

public interface IPublicDbContext
{
    IQueryable<PublicTenantRow> Tenants { get; }

    IQueryable<PublicLineRow> Lines { get; }

    IQueryable<PublicRouteRow> Routes { get; }

    IQueryable<PublicLandmarkRow> Landmarks { get; }

    IQueryable<PublicFareTableRow> FareTables { get; }

    IQueryable<PublicFareCategoryRow> FareCategories { get; }

    IQueryable<PublicFareRuleRow> FareRules { get; }

    Task<IReadOnlyList<NearbyRouteRow>> FindNearbyRoutesAsync(
        double latitude,
        double longitude,
        int radiusM,
        int maxLines,
        IReadOnlyCollection<Guid>? lineIds,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ZoneHitRow>> FindZonesAtAsync(
        double latitude,
        double longitude,
        IReadOnlyCollection<Guid> zoneIds,
        CancellationToken cancellationToken);
}

public sealed class PublicTenantRow
{
    private PublicTenantRow()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;
}

public sealed class PublicLineRow
{
    private PublicLineRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Color { get; private set; } = string.Empty;

    public bool Active { get; private set; }
}

public sealed class PublicRouteRow
{
    private PublicRouteRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid LineId { get; private set; }

    public Direction Direction { get; private set; }

    public int Version { get; private set; }

    public RouteStatus Status { get; private set; }

    public int LengthM { get; private set; }

    public LineString DisplayGeometry { get; private set; } = null!;

    public DateTimeOffset? PublishedAt { get; private set; }
}

public sealed class PublicLandmarkRow
{
    private PublicLandmarkRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid RouteId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public Point Geometry { get; private set; } = null!;

    public int ProgressM { get; private set; }
}

public sealed class NearbyRouteRow
{
    private NearbyRouteRow()
    {
    }

    public Guid LineId { get; private set; }

    public Direction Direction { get; private set; }

    public double DistanceM { get; private set; }
}

public sealed class PublicFareTableRow
{
    private PublicFareTableRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid LineId { get; private set; }

    public int Version { get; private set; }

    public FareTableStatus Status { get; private set; }

    public DateTimeOffset? EffectiveFrom { get; private set; }
}

public sealed class PublicFareCategoryRow
{
    private PublicFareCategoryRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid FareTableId { get; private set; }

    public PassengerCategory Category { get; private set; }

    public FareCalculation Calculation { get; private set; }

    public int? DiscountPercent { get; private set; }
}

public sealed class PublicFareRuleRow
{
    private PublicFareRuleRow()
    {
    }

    public Guid Id { get; private set; }

    public Guid FareTableId { get; private set; }

    public Guid OriginZoneId { get; private set; }

    public Guid DestinationZoneId { get; private set; }

    public string? OriginZoneName { get; private set; }

    public string? DestinationZoneName { get; private set; }

    public PassengerCategory Category { get; private set; }

    public int? AmountCents { get; private set; }
}

public sealed class ZoneHitRow
{
    private ZoneHitRow()
    {
    }

    public Guid ZoneId { get; private set; }

    public double DepthM { get; private set; }
}
