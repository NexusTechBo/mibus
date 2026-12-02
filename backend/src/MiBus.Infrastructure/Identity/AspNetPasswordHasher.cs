using MiBus.Application.Identity;
using Microsoft.AspNetCore.Identity;

namespace MiBus.Infrastructure.Identity;

internal sealed class AspNetPasswordHasher : Application.Identity.IPasswordHasher
{
    private static readonly PasswordHasher<Credential> Hasher = new();

    private static readonly Lazy<string> DummyHash = new(() => Hasher.HashPassword(Credential.Instance, OpaqueToken.New()));

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return Hasher.HashPassword(Credential.Instance, password);
    }

    public bool Verify(string? hash, string password)
    {
        try
        {
            var result = Hasher.VerifyHashedPassword(Credential.Instance, hash ?? DummyHash.Value, password ?? string.Empty);
            return hash is not null && result != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed class Credential
    {
        public static readonly Credential Instance = new();
    }
}
