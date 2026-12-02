using MiBus.Domain.Common;
using MiBus.Domain.Routes;
using NetTopologySuite.Geometries;

namespace MiBus.Domain.Zones;

public sealed class Zone : Entity, ITenantOwned
{
    public const int NameMaxLength = 120;
    public const int MaxOverlapM2 = 1000;

    private Zone()
    {
    }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public Polygon Geometry { get; private set; } = null!;

    public ZoneStatus Status { get; private set; }

    public bool IsActive => Status == ZoneStatus.Active;

    public static Zone Create(string name, Polygon geometry)
    {
        var zone = new Zone { Status = ZoneStatus.Active };
        zone.Update(name, geometry);
        return zone;
    }

    public void Update(string name, Polygon geometry)
    {
        if (!IsActive)
        {
            throw new DomainException("Una zona archivada no se puede modificar.");
        }

        Name = DomainText.RequiredName(name, NameMaxLength, "el nombre de la zona");
        Geometry = EnsurePolygon(geometry);
    }

    public void Archive()
    {
        if (!IsActive)
        {
            throw new DomainException("La zona ya está archivada.");
        }

        Status = ZoneStatus.Archived;
    }

    public static Polygon EnsurePolygon(Polygon? geometry) =>
        geometry is { IsEmpty: false, SRID: RouteGeometry.Srid, NumInteriorRings: 0, IsValid: true }
            ? geometry
            : throw new DomainException("El límite de la zona no es un polígono válido.");
}
