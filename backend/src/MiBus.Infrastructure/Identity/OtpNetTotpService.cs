using MiBus.Application.Identity;
using OtpNet;

namespace MiBus.Infrastructure.Identity;

internal sealed class OtpNetTotpService : ITotpService
{
    public const string Issuer = "MiBus";
    public const int StepSeconds = 30;
    public const int SecretLength = 20;

    private static readonly VerificationWindow Window = new(previous: 1, future: 1);

    public byte[] GenerateSecret() => KeyGeneration.GenerateRandomKey(SecretLength);

    public string ToBase32(byte[] secret) => Base32Encoding.ToString(secret).TrimEnd('=');

    public string BuildOtpAuthUri(byte[] secret, string accountName)
    {
        var label = Uri.EscapeDataString($"{Issuer}:{accountName}");
        return $"otpauth://totp/{label}?secret={ToBase32(secret)}&issuer={Uri.EscapeDataString(Issuer)}" +
            $"&algorithm=SHA1&digits={TotpCode.Length}&period={StepSeconds}";
    }

    public long? FindMatchingStep(byte[] secret, string code, DateTimeOffset at)
    {
        if (!TotpCode.IsWellFormed(code))
        {
            return null;
        }

        var totp = new Totp(secret, step: StepSeconds, mode: OtpHashMode.Sha1, totpSize: TotpCode.Length);
        return totp.VerifyTotp(at.UtcDateTime, TotpCode.Normalize(code), out var step, Window) ? step : null;
    }
}
