using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;

namespace MiBus.UnitTests.Domain;

public sealed class NormalizationTests
{
    [Theory]
    [InlineData("1234abc", "1234ABC")]
    [InlineData(" 1234 - abc ", "1234ABC")]
    [InlineData("2345-XYZ", "2345XYZ")]
    public void Plate_IsUppercasedWithoutSpacesOrHyphens(string input, string expected) =>
        Assert.Equal(expected, FleetText.Plate(input));

    [Theory]
    [InlineData("12", "12")]
    [InlineData(" 12a ", "12A")]
    [InlineData("1 2-b", "12B")]
    public void InternalNumber_AcceptsDigitsAndLetters(string input, string expected) =>
        Assert.Equal(expected, FleetText.InternalNumber(input));

    [Theory]
    [InlineData(" 1234567 lp ", "1234567LP")]
    [InlineData("1234567-1b", "12345671B")]
    public void Ci_IsUppercasedWithoutSeparators(string input, string expected) =>
        Assert.Equal(expected, FleetText.Ci(input));

    [Theory]
    [InlineData("1234567-1B")]
    [InlineData("1234567 1B")]
    [InlineData("1234567 - 1b")]
    [InlineData(" 1234567-1-b ")]
    public void Ci_SpellingVariants_NormalizeToTheSameValueForDriversAndOwners(string input)
    {
        Assert.Equal("12345671B", FleetText.Ci(input));
        Assert.Equal("12345671B", Owner.Create("Ana", input, null).Ci);
        Assert.Equal(
            "12345671B",
            Driver.Create("Ana", input, "7", "L1", "C", new DateOnly(2030, 1, 1), "pin-hash").Ci);
    }

    [Fact]
    public void Ci_WithInvalidCharacters_Throws() =>
        Assert.Throws<DomainException>(() => FleetText.Ci("1234567/LP"));

    [Theory]
    [InlineData(" c ", "C")]
    [InlineData("b 1", "B1")]
    public void LicenseCategory_IsFreeTextUppercasedWithoutSpaces(string input, string expected) =>
        Assert.Equal(expected, FleetText.LicenseCategory(input));

    [Theory]
    [InlineData(" Juan.Perez@Mail.COM ", "juan.perez@mail.com")]
    [InlineData("ADMIN@MIBUS.BO", "admin@mibus.bo")]
    public void Email_IsTrimmedAndLowercased(string input, string expected) =>
        Assert.Equal(expected, EmailAddress.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData("sin-arroba")]
    [InlineData("@mibus.bo")]
    [InlineData("a@")]
    [InlineData("a@b@c")]
    [InlineData("a b@c.bo")]
    public void Email_Invalid_Throws(string input) =>
        Assert.Throws<DomainException>(() => EmailAddress.Normalize(input));

    [Fact]
    public void Email_LongerThan254_Throws() =>
        Assert.Throws<DomainException>(() => EmailAddress.Normalize(new string('a', 250) + "@x.bo"));

    [Theory]
    [InlineData("12#")]
    [InlineData("ñ1")]
    public void Plate_WithInvalidCharacters_Throws(string input) =>
        Assert.Throws<DomainException>(() => FleetText.Plate(input));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData(" - ")]
    public void Plate_Empty_Throws(string? input) =>
        Assert.Throws<DomainException>(() => FleetText.Plate(input));

    [Fact]
    public void InternalNumber_LongerThan10_Throws() =>
        Assert.Throws<DomainException>(() => FleetText.InternalNumber("12345678901"));

    [Fact]
    public void Names_AreTrimmedAndCollapsed() =>
        Assert.Equal("Juan Pérez", Owner.Create("  Juan   Pérez ", null, null).FullName);

    [Fact]
    public void Owner_OptionalFields_BlankBecomeNull()
    {
        var owner = Owner.Create("Ana", "  ", "");

        Assert.Null(owner.Ci);
        Assert.Null(owner.Phone);
    }

    [Theory]
    [InlineData(" Central-Norte ", "central-norte")]
    [InlineData("cc105", "cc105")]
    public void Slug_IsTrimmedAndLowercased(string input, string expected) =>
        Assert.Equal(expected, Tenant.NormalizeSlug(input));

    [Theory]
    [InlineData("con espacio")]
    [InlineData("-inicio")]
    [InlineData("doble--guion")]
    [InlineData("")]
    public void Slug_Invalid_Throws(string input) =>
        Assert.Throws<DomainException>(() => Tenant.NormalizeSlug(input));

    [Theory]
    [InlineData("1e88e5", "#1E88E5")]
    [InlineData(" #abcdef ", "#ABCDEF")]
    public void LineColor_IsNormalized(string input, string expected) =>
        Assert.Equal(expected, Line.NormalizeColor(input));

    [Theory]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("")]
    public void LineColor_Invalid_Throws(string input) =>
        Assert.Throws<DomainException>(() => Line.NormalizeColor(input));

    [Fact]
    public void LineCode_IsUppercased() =>
        Assert.Equal("105A", Line.Create(" 105a ", "Cala Cala", "#000000").Code);
}
