using MiBus.Application.Fares;
using MiBus.Application.Public;
using MiBus.Domain.Fares;

namespace MiBus.UnitTests.Fares;

public sealed class FareValidatorsTests
{
    private const uint RowVersion = 7;

    private static readonly Guid Cercado = Guid.Parse("00000000-0000-0000-0000-0000000a0001");
    private static readonly Guid Quillacollo = Guid.Parse("00000000-0000-0000-0000-0000000a0002");

    private readonly UpdateFareTableRequestValidator _validator = new();

    [Fact]
    public void Update_AValidMatrix_Passes()
    {
        var request = new UpdateFareTableRequest(
            [new(PassengerCategory.General, FareCalculation.FixedAmount), new(PassengerCategory.Student, FareCalculation.DiscountPercent, 50)],
            [new(Cercado, Cercado, PassengerCategory.General, 300), new(Quillacollo, Cercado, PassengerCategory.General, 450), new(Cercado, Quillacollo, PassengerCategory.Senior)],
            RowVersion);

        Assert.True(_validator.Validate(request).IsValid);
    }

    [Fact]
    public void Update_TheSameSegmentInBothDirections_IsRejectedOnRules()
    {
        var request = new UpdateFareTableRequest(
            [],
            [new(Cercado, Quillacollo, PassengerCategory.General, 400), new(Quillacollo, Cercado, PassengerCategory.General, 450)],
            RowVersion);

        var result = _validator.Validate(request);

        Assert.Contains(result.Errors, e => e.PropertyName == "rules" && e.ErrorMessage.Contains("B ↔ A", StringComparison.Ordinal));
    }

    [Fact]
    public void Update_AmountsForADiscountCategory_AreRejected()
    {
        var request = new UpdateFareTableRequest(
            [new(PassengerCategory.Student, FareCalculation.DiscountPercent, 50)],
            [new(Cercado, Cercado, PassengerCategory.Student, 150)],
            RowVersion);

        Assert.Contains(_validator.Validate(request).Errors, e => e.PropertyName == "rules");
    }

    [Theory]
    [InlineData(PassengerCategory.General, FareCalculation.DiscountPercent, 10, "Categories[0].Calculation")]
    [InlineData(PassengerCategory.Student, FareCalculation.FixedAmount, 10, "Categories[0].DiscountPercent")]
    [InlineData(PassengerCategory.Student, FareCalculation.DiscountPercent, 0, "Categories[0].DiscountPercent")]
    [InlineData(PassengerCategory.Senior, FareCalculation.DiscountPercent, 101, "Categories[0].DiscountPercent")]
    public void Update_InvalidCategories_AreRejected(PassengerCategory category, FareCalculation calculation, int percent, string property)
    {
        var request = new UpdateFareTableRequest([new(category, calculation, percent)], [], RowVersion);

        Assert.Contains(_validator.Validate(request).Errors, e => e.PropertyName == property);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(FareTable.MaxAmountCents + 1)]
    public void Update_NonPositiveOrHugeAmounts_AreRejected(int amount)
    {
        var request = new UpdateFareTableRequest([], [new(Cercado, Cercado, PassengerCategory.General, amount)], RowVersion);

        Assert.Contains(_validator.Validate(request).Errors, e => e.PropertyName == "Rules[0].AmountCents");
    }

    [Fact]
    public void Update_TooManyRules_AreRejected()
    {
        var rules = Enumerable.Range(0, FareTable.MaxRules + 1)
            .Select(_ => new FareRuleInput(Guid.NewGuid(), Guid.NewGuid(), PassengerCategory.General, 300))
            .ToList();

        Assert.Contains(_validator.Validate(new UpdateFareTableRequest([], rules, RowVersion)).Errors, e => e.PropertyName == "Rules");
    }

    [Fact]
    public void Update_WithoutRowVersion_IsRejected()
    {
        var result = _validator.Validate(new UpdateFareTableRequest([], [], RowVersion: 0));

        Assert.Equal(["RowVersion"], result.Errors.Select(e => e.PropertyName));
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(1u, true)]
    [InlineData(uint.MaxValue, true)]
    public void Publish_RequiresTheRowVersion(uint rowVersion, bool valid)
    {
        var result = new PublishFareTableRequestValidator().Validate(new PublishFareTableRequest(rowVersion));

        Assert.Equal(valid, result.IsValid);
        Assert.Equal(valid ? [] : ["RowVersion"], result.Errors.Select(e => e.PropertyName));
    }

    [Theory]
    [InlineData(null, -66.1, null, null, "FromLat")]
    [InlineData(-17.4, null, null, null, "FromLng")]
    [InlineData(-17.4, -66.1, -17.5, null, "toLat")]
    [InlineData(-91d, -66.1, null, null, "FromLat")]
    [InlineData(-17.4, -66.1, -17.5, 181d, "ToLng")]
    public void Quote_RequiresAnOriginAndACompleteDestination(double? fromLat, double? fromLng, double? toLat, double? toLng, string property)
    {
        var result = new PublicFareQuoteQueryValidator().Validate(new PublicFareQuoteQuery(fromLat, fromLng, toLat, toLng));

        Assert.Contains(result.Errors, e => e.PropertyName == property);
    }
}
