using System.Security.Cryptography;
using MiBus.Application.Identity;
using Microsoft.Extensions.Options;

namespace MiBus.Infrastructure.Identity;

public sealed class TotpEncryptionOptions
{
    public const int KeyLength = 32;

    public string? TotpEncryptionKey { get; set; }

    public static bool TryDecodeKey(string? value, out byte[] key)
    {
        key = [];
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            key = Convert.FromBase64String(value.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        return key.Length == KeyLength;
    }
}

internal sealed class AesGcmTotpSecretProtector(IOptions<TotpEncryptionOptions> options) : ITotpSecretProtector
{
    public const string VersionPrefix = "v1:";

    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly Lazy<byte[]> _key = new(() => TotpEncryptionOptions.TryDecodeKey(options.Value.TotpEncryptionKey, out var key)
        ? key
        : throw new InvalidOperationException(
            $"Auth:TotpEncryptionKey debe ser una clave de {TotpEncryptionOptions.KeyLength} bytes en Base64."));

    public string Protect(byte[] secret, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var payload = new byte[NonceSize + secret.Length + TagSize];
        var nonce = payload.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key.Value, TagSize);
        aes.Encrypt(nonce, secret, payload.AsSpan(NonceSize, secret.Length), payload.AsSpan(NonceSize + secret.Length), userId.ToByteArray());
        return VersionPrefix + Convert.ToBase64String(payload);
    }

    public byte[] Unprotect(string protectedSecret, Guid userId)
    {
        if (string.IsNullOrEmpty(protectedSecret) || !protectedSecret.StartsWith(VersionPrefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("El secreto TOTP no tiene un formato reconocido.");
        }

        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(protectedSecret[VersionPrefix.Length..]);
        }
        catch (FormatException error)
        {
            throw new CryptographicException("El secreto TOTP no tiene un formato reconocido.", error);
        }

        if (payload.Length <= NonceSize + TagSize)
        {
            throw new CryptographicException("El secreto TOTP está incompleto.");
        }

        var secret = new byte[payload.Length - NonceSize - TagSize];
        using var aes = new AesGcm(_key.Value, TagSize);
        aes.Decrypt(
            payload.AsSpan(0, NonceSize),
            payload.AsSpan(NonceSize, secret.Length),
            payload.AsSpan(NonceSize + secret.Length),
            secret,
            userId.ToByteArray());
        return secret;
    }
}
