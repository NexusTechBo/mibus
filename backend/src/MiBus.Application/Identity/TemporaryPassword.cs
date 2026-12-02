using System.Security.Cryptography;

namespace MiBus.Application.Identity;

public static class TemporaryPassword
{
    public const int Length = 16;

    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public static string Generate() => new(RandomNumberGenerator.GetItems<char>(Alphabet, Length));
}
