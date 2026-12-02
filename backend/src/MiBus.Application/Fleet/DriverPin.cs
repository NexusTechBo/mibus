using System.Globalization;
using System.Security.Cryptography;

namespace MiBus.Application.Fleet;

public static class DriverPin
{
    public const int Length = 6;

    private const int Upper = 1_000_000;

    public static string Generate() =>
        RandomNumberGenerator.GetInt32(0, Upper).ToString("D6", CultureInfo.InvariantCulture);
}
