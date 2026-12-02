using MiBus.Domain.Common;
using MiBus.Domain.Zones;

namespace MiBus.Domain.Fares;

public sealed class FareRule : Entity, ITenantOwned
{
    private FareRule()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid FareTableId { get; private set; }

    public Guid OriginZoneId { get; private set; }

    public Guid DestinationZoneId { get; private set; }

    public string? OriginZoneName { get; private set; }

    public string? DestinationZoneName { get; private set; }

    public PassengerCategory Category { get; private set; }

    public int? AmountCents { get; private set; }

    public FareSegment Segment => FareSegment.Between(OriginZoneId, DestinationZoneId);

    internal static FareRule For(FareTable table, FareSegment segment, PassengerCategory category, int? amountCents) => new()
    {
        TenantId = table.TenantId,
        FareTableId = table.Id,
        OriginZoneId = segment.OriginZoneId,
        DestinationZoneId = segment.DestinationZoneId,
        Category = category,
        AmountCents = amountCents,
    };

    internal void SetAmount(int? amountCents) => AmountCents = amountCents;

    internal void CopyZoneNames(IReadOnlyDictionary<Guid, string> zoneNames)
    {
        OriginZoneName = DomainText.RequiredName(zoneNames[OriginZoneId], Zone.NameMaxLength, "el nombre de la zona");
        DestinationZoneName = DomainText.RequiredName(zoneNames[DestinationZoneId], Zone.NameMaxLength, "el nombre de la zona");
    }
}
