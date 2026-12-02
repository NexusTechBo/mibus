using MiBus.Domain.Common;

namespace MiBus.Domain.Fares;

public readonly record struct FareSegment
{
    private FareSegment(Guid originZoneId, Guid destinationZoneId)
    {
        OriginZoneId = originZoneId;
        DestinationZoneId = destinationZoneId;
    }

    public Guid OriginZoneId { get; }

    public Guid DestinationZoneId { get; }

    public bool IsWithinOneZone => OriginZoneId == DestinationZoneId;

    public static FareSegment Between(Guid firstZoneId, Guid secondZoneId)
    {
        if (firstZoneId == Guid.Empty || secondZoneId == Guid.Empty)
        {
            throw new DomainException("Seleccione las zonas de origen y destino del tramo.");
        }

        return firstZoneId.CompareTo(secondZoneId) <= 0
            ? new FareSegment(firstZoneId, secondZoneId)
            : new FareSegment(secondZoneId, firstZoneId);
    }

    public bool Touches(Guid zoneId) => OriginZoneId == zoneId || DestinationZoneId == zoneId;
}

public sealed record FareCategorySetting(PassengerCategory Category, FareCalculation Calculation, int? DiscountPercent = null);

public sealed record FareAmount(FareSegment Segment, PassengerCategory Category, int? AmountCents);

public static class FareMoney
{
    public const int RoundingStepCents = 10;

    public static int ApplyDiscount(int generalCents, int discountPercent)
    {
        if (generalCents <= 0)
        {
            throw new DomainException("La tarifa general debe ser mayor a cero para calcular un descuento.");
        }

        if (discountPercent is < FareTable.MinDiscountPercent or > FareTable.MaxDiscountPercent)
        {
            throw new DomainException(
                $"El descuento debe estar entre {FareTable.MinDiscountPercent} % y {FareTable.MaxDiscountPercent} %.");
        }

        var hundredthsOfCent = (long)generalCents * (100 - discountPercent);
        var unit = 100L * RoundingStepCents;
        return (int)((hundredthsOfCent + (unit / 2)) / unit * RoundingStepCents);
    }
}
