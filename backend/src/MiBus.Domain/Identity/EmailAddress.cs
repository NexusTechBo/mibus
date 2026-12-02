using MiBus.Domain.Common;

namespace MiBus.Domain.Identity;

public static class EmailAddress
{
    public const int MaxLength = 254;

    public static string Normalize(string? email)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            throw new DomainException("Ingrese el correo.");
        }

        if (normalized.Length > MaxLength)
        {
            throw new DomainException($"El correo no puede tener más de {MaxLength} caracteres.");
        }

        var at = normalized.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0
            || at != normalized.LastIndexOf('@')
            || at == normalized.Length - 1
            || normalized.Any(char.IsWhiteSpace))
        {
            throw new DomainException("El correo no es válido.");
        }

        return normalized;
    }
}
