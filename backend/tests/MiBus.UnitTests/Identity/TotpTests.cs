using System.Security.Cryptography;
using MiBus.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using OtpNet;

namespace MiBus.UnitTests.Identity;

public sealed class TotpTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 10, TimeSpan.Zero);

    private readonly OtpNetTotpService _totp = new();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-30, -1)]
    [InlineData(30, 1)]
    public void FindMatchingStep_AcceptsOneStepEachSide(int offsetSeconds, int expectedStepOffset)
    {
        var secret = _totp.GenerateSecret();
        var code = new Totp(secret).ComputeTotp(Now.AddSeconds(offsetSeconds).UtcDateTime);

        var step = _totp.FindMatchingStep(secret, code, Now);

        Assert.Equal((Now.ToUnixTimeSeconds() / 30) + expectedStepOffset, step);
    }

    [Theory]
    [InlineData(-60)]
    [InlineData(60)]
    public void FindMatchingStep_RejectsCodesOutsideTheWindow(int offsetSeconds)
    {
        var secret = _totp.GenerateSecret();
        var code = new Totp(secret).ComputeTotp(Now.AddSeconds(offsetSeconds).UtcDateTime);

        Assert.Null(_totp.FindMatchingStep(secret, code, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("abcdef")]
    [InlineData("1234567")]
    public void FindMatchingStep_RejectsMalformedCodes(string code) =>
        Assert.Null(_totp.FindMatchingStep(_totp.GenerateSecret(), code, Now));

    [Fact]
    public void FindMatchingStep_IgnoresSpacesInTheCode()
    {
        var secret = _totp.GenerateSecret();
        var code = new Totp(secret).ComputeTotp(Now.UtcDateTime);

        Assert.NotNull(_totp.FindMatchingStep(secret, code[..3] + " " + code[3..], Now));
    }

    [Fact]
    public void OtpAuthUri_HasIssuerLabelAndParameters()
    {
        var secret = _totp.GenerateSecret();

        var uri = _totp.BuildOtpAuthUri(secret, "ana@central.bo");

        Assert.Equal(
            $"otpauth://totp/MiBus%3Aana%40central.bo?secret={_totp.ToBase32(secret)}&issuer=MiBus&algorithm=SHA1&digits=6&period=30",
            uri);
        Assert.Equal(20, secret.Length);
        Assert.DoesNotContain('=', _totp.ToBase32(secret));
    }
}

public sealed class AesGcmTotpSecretProtectorTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly AesGcmTotpSecretProtector _protector = Create(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void ProtectAndUnprotect_RoundTrips()
    {
        var secret = RandomNumberGenerator.GetBytes(20);

        var protectedSecret = _protector.Protect(secret, UserId);

        Assert.StartsWith("v1:", protectedSecret, StringComparison.Ordinal);
        Assert.Equal(secret, _protector.Unprotect(protectedSecret, UserId));
        Assert.NotEqual(protectedSecret, _protector.Protect(secret, UserId));
    }

    [Fact]
    public void Unprotect_TamperedCiphertext_Throws()
    {
        var protectedSecret = _protector.Protect(RandomNumberGenerator.GetBytes(20), UserId);
        var payload = Convert.FromBase64String(protectedSecret[3..]);
        payload[15] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect("v1:" + Convert.ToBase64String(payload), UserId));
    }

    [Fact]
    public void Unprotect_ForAnotherUser_Throws()
    {
        var protectedSecret = _protector.Protect(RandomNumberGenerator.GetBytes(20), UserId);

        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(protectedSecret, Guid.NewGuid()));
    }

    [Fact]
    public void Unprotect_WithAnotherKey_Throws()
    {
        var protectedSecret = _protector.Protect(RandomNumberGenerator.GetBytes(20), UserId);

        Assert.ThrowsAny<CryptographicException>(() => Create(RandomNumberGenerator.GetBytes(32)).Unprotect(protectedSecret, UserId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("v2:AAAA")]
    [InlineData("v1:no-es-base64")]
    [InlineData("v1:AAAA")]
    public void Unprotect_UnknownFormat_Throws(string value) =>
        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(value, UserId));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("corta")]
    public void InvalidKey_FailsOnUse(string? key)
    {
        var protector = new AesGcmTotpSecretProtector(Options.Create(new TotpEncryptionOptions { TotpEncryptionKey = key }));

        Assert.Throws<InvalidOperationException>(() => protector.Protect([1, 2, 3], UserId));
    }

    private static AesGcmTotpSecretProtector Create(byte[] key) =>
        new(Options.Create(new TotpEncryptionOptions { TotpEncryptionKey = Convert.ToBase64String(key) }));
}
