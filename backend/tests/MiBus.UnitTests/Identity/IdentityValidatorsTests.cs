using MiBus.Application.Identity;
using MiBus.Application.Identity.Login.Contracts;

namespace MiBus.UnitTests.Identity;

public sealed class IdentityValidatorsTests
{
    [Theory]
    [InlineData("123456", true)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12a456", false)]
    [InlineData("", false)]
    public void DriverLogin_PinMustBeSixDigits(string pin, bool valid)
    {
        var result = new DriverLoginRequestValidator().Validate(new DriverLoginRequest("1234567", pin, "device-1"));

        Assert.Equal(valid, result.IsValid);
        if (!valid)
        {
            Assert.Contains(result.Errors, error => error.PropertyName == nameof(DriverLoginRequest.Pin));
        }
    }

    [Fact]
    public void DriverLogin_RequiresDeviceIdAndBoundsOptionalFields()
    {
        var result = new DriverLoginRequestValidator().Validate(
            new DriverLoginRequest("1234567", "123456", "", new string('m', 121), new string('s', 61)));

        Assert.Equal(
            ["DeviceId", "DeviceModel", "TenantSlug"],
            result.Errors.Select(error => error.PropertyName).Order(StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [InlineData("123456", null, true)]
    [InlineData("123 456", null, true)]
    [InlineData(null, "ABCDE-FGHJK", true)]
    [InlineData(null, null, false)]
    [InlineData("123456", "ABCDEFGHJK", false)]
    [InlineData("12345", null, false)]
    [InlineData(null, "ABC", false)]
    public void MfaLogin_RequiresExactlyOneWellFormedCode(string? code, string? recoveryCode, bool valid)
    {
        var result = new MfaLoginRequestValidator().Validate(new MfaLoginRequest("challenge", code, recoveryCode));

        Assert.Equal(valid, result.IsValid);
    }

    [Theory]
    [InlineData("123456789", false)]
    [InlineData("1234567890", true)]
    public void NewPassword_HasAMinimumOfTenCharacters(string password, bool valid)
    {
        var result = new ChangePasswordRequestValidator().Validate(new ChangePasswordRequest("actual", password));

        Assert.Equal(valid, result.IsValid);
        if (!valid)
        {
            Assert.Equal(PasswordPolicy.TooShortMessage, Assert.Single(result.Errors).ErrorMessage);
        }
    }

    [Fact]
    public void NewPassword_HasNoCompositionRules()
    {
        var result = new InitialPasswordRequestValidator().Validate(new InitialPasswordRequest("challenge", "aaaaaaaaaa"));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void PasswordPolicy_ComparesWithEmailIgnoringCase() =>
        Assert.True(PasswordPolicy.EqualsEmail(" Ana@Central.BO ", "ana@central.bo"));

    [Fact]
    public void RecoveryCodes_AreBase32_AndNormalizeBeforeHashing()
    {
        var codes = RecoveryCodes.Generate(10);

        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches("^[A-Z2-7]{10}$", code));
        Assert.Equal(RecoveryCodes.Hash("ABCDEFGHJK"), RecoveryCodes.Hash(" abcde-fghjk "));
    }

    [Fact]
    public void OpaqueToken_Has256BitsOfEntropyAndAStableHash()
    {
        var token = OpaqueToken.New();

        Assert.Equal(43, token.Length);
        Assert.Equal(32, OpaqueToken.Hash(token).Length);
        Assert.Equal(OpaqueToken.Hash(token), OpaqueToken.Hash(token));
        Assert.NotEqual(token, OpaqueToken.New());
    }
}
