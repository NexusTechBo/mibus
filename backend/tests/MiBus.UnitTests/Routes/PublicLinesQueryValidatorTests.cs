using MiBus.Application.Public;

namespace MiBus.UnitTests.Routes;

public sealed class PublicLinesQueryValidatorTests
{
    private readonly FindPublicLinesQueryValidator _validator = new();

    [Theory]
    [InlineData(-17.39, -66.16, null, null)]
    [InlineData(-17.39, -66.16, 2000, null)]
    [InlineData(-17.39, -66.16, 1, "105")]
    [InlineData(null, null, null, "cala")]
    public void Valid(double? lat, double? lng, int? radiusM, string? q) =>
        Assert.True(_validator.Validate(new FindPublicLinesQuery(lat, lng, radiusM, q)).IsValid);

    [Theory]
    [InlineData(null, null, null, null, "q")]
    [InlineData(null, null, null, "  ", "q")]
    [InlineData(-17.39, null, null, null, "lat")]
    [InlineData(null, -66.16, null, "105", "lat")]
    [InlineData(-17.39, -66.16, 2001, null, "RadiusM")]
    [InlineData(-17.39, -66.16, 0, null, "RadiusM")]
    [InlineData(-91.0, -66.16, null, null, "Lat")]
    [InlineData(-17.39, 181.0, null, null, "Lng")]
    public void Invalid(double? lat, double? lng, int? radiusM, string? q, string property)
    {
        var result = _validator.Validate(new FindPublicLinesQuery(lat, lng, radiusM, q));

        Assert.Contains(result.Errors, error => error.PropertyName == property);
    }

    [Fact]
    public void LongSearch_IsInvalid() =>
        Assert.False(_validator.Validate(new FindPublicLinesQuery(Q: new string('a', 101))).IsValid);
}
