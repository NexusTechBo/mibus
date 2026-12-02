using System.Security.Cryptography;
using System.Text;

namespace MiBus.Application.Identity;

public static class SecurityStampFingerprint
{
    public static string Of(string securityStamp) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp)), 0, 16);

    public static bool Matches(string securityStamp, string fingerprint) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Of(securityStamp)),
            Encoding.ASCII.GetBytes(fingerprint));
}
