using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace MiBus.Application.Identity;

public static class OpaqueToken
{
    public const int ByteLength = 32;

    public static string New() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength));

    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
