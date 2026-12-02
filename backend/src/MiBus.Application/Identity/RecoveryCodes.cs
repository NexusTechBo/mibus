using System.Security.Cryptography;
using System.Text;

namespace MiBus.Application.Identity;

public static class RecoveryCodes
{
    public const int Length = 10;

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string[] Generate(int count) =>
        [.. Enumerable.Range(0, count).Select(_ => new string(RandomNumberGenerator.GetItems<char>(Alphabet, Length)))];

    public static string Normalize(string code)
    {
        var builder = new StringBuilder(code.Length);
        foreach (var character in code)
        {
            if (!char.IsWhiteSpace(character) && character != '-')
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.ToString();
    }

    public static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(code)));
}
