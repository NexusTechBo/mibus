using MiBus.Application.Fleet;
using MiBus.Application.Identity;

namespace MiBus.UnitTests.Administration;

public sealed class SecretGenerationTests
{
    private const int Samples = 2_000;

    [Fact]
    public void DriverPin_HasSixAsciiDigits()
    {
        for (var i = 0; i < Samples; i++)
        {
            var pin = DriverPin.Generate();

            Assert.Equal(DriverPin.Length, pin.Length);
            Assert.All(pin, character => Assert.True(char.IsAsciiDigit(character)));
        }
    }

    [Fact]
    public void DriverPin_KeepsLeadingZerosAndVaries()
    {
        var pins = Enumerable.Range(0, Samples).Select(_ => DriverPin.Generate()).ToList();

        Assert.True(pins.Distinct(StringComparer.Ordinal).Count() > Samples * 0.95);
        Assert.Contains(pins, pin => pin[0] == '0');
        Assert.Equal(10, pins.SelectMany(pin => pin).Distinct().Count());
    }

    [Fact]
    public void TemporaryPassword_MeetsThePasswordPolicyAndUsesTheUnambiguousAlphabet()
    {
        for (var i = 0; i < Samples; i++)
        {
            var password = TemporaryPassword.Generate();

            Assert.Equal(TemporaryPassword.Length, password.Length);
            Assert.InRange(password.Length, PasswordPolicy.MinLength, PasswordPolicy.MaxLength);
            Assert.All(password, character => Assert.Contains(character, TemporaryPassword.Alphabet));
            Assert.DoesNotContain(password, character => character is '0' or 'O' or '1' or 'l' or 'I');
        }
    }

    [Fact]
    public void TemporaryPassword_IsNotRepeated()
    {
        var passwords = Enumerable.Range(0, Samples).Select(_ => TemporaryPassword.Generate()).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(Samples, passwords.Count);
    }
}
