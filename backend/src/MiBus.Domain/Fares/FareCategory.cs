using MiBus.Domain.Common;

namespace MiBus.Domain.Fares;

public sealed class FareCategory : Entity, ITenantOwned
{
    private FareCategory()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid FareTableId { get; private set; }

    public PassengerCategory Category { get; private set; }

    public FareCalculation Calculation { get; private set; }

    public int? DiscountPercent { get; private set; }

    public bool IsDiscount => Calculation == FareCalculation.DiscountPercent;

    internal static FareCategory For(FareTable table, PassengerCategory category) => new()
    {
        TenantId = table.TenantId,
        FareTableId = table.Id,
        Category = category,
        Calculation = FareCalculation.FixedAmount,
    };

    internal void Configure(FareCalculation calculation, int? discountPercent)
    {
        Calculation = calculation;
        DiscountPercent = discountPercent;
    }

    internal FareCategorySetting ToSetting() => new(Category, Calculation, DiscountPercent);
}
