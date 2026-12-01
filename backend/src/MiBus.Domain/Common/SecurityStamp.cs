using System.Security.Cryptography;

namespace MiBus.Domain.Common;

public static class SecurityStamp
{
    public const int MaxLength = 64;

    public static string New() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}
