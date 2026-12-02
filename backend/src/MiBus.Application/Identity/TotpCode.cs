namespace MiBus.Application.Identity;

public static class TotpCode
{
    public const int Length = 6;

    public static string Normalize(string? code) =>
        new([.. (code ?? string.Empty).Where(character => !char.IsWhiteSpace(character))]);

    public static bool IsWellFormed(string? code)
    {
        var normalized = Normalize(code);
        return normalized.Length == Length && normalized.All(char.IsAsciiDigit);
    }
}
