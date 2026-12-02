using Microsoft.IdentityModel.Tokens;

namespace MiBus.Api.Auth;

internal sealed class JwtOptions
{
    public const string Section = "Auth:Jwt";
    public const string Issuer = "mibus-api";
    public const int MinKeyLength = 32;

    public const string InvalidKeyMessage =
        "Auth:Jwt:SigningKey debe ser una clave de al menos 256 bits (32 bytes) codificada en Base64. " +
        "Genere una con: openssl rand -base64 32";

    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    private SymmetricSecurityKey? _key;

    public string? SigningKey { get; set; }

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan ChallengeLifetime { get; set; } = TimeSpan.FromMinutes(5);

    public bool HasValidSigningKey() => TryDecodeKey(SigningKey, out _);

    public SymmetricSecurityKey GetSigningKey() => _key ??= TryDecodeKey(SigningKey, out var bytes)
        ? new SymmetricSecurityKey(bytes)
        : throw new InvalidOperationException(InvalidKeyMessage);

    private static bool TryDecodeKey(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(value.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        return bytes.Length >= MinKeyLength;
    }
}

internal sealed class AuthSecurityOptions
{
    public const string Section = "Auth";

    public string[] AllowedOrigins { get; set; } = [];

    public int LoginPermitsPerMinute { get; set; } = 30;

    public int RefreshPermitsPerMinute { get; set; } = 600;

    public bool HasAllowedOrigins() => AllowedOrigins.Any(origin => !string.IsNullOrWhiteSpace(origin));
}

internal static class DevelopmentAuthKeys
{
    public const string JwtSigningKey = "dEijkZ9+XCZMMGclp14/ashaLRymU2CrAY/nmGtM874=";
    public const string TotpEncryptionKey = "67WbYbb9rp9sqI3dId+/aFZdQGrAG+NCAUJaLq5TtFc=";

    public static bool IsDevelopmentKey(string? value) =>
        string.Equals(value?.Trim(), JwtSigningKey, StringComparison.Ordinal)
        || string.Equals(value?.Trim(), TotpEncryptionKey, StringComparison.Ordinal);
}
