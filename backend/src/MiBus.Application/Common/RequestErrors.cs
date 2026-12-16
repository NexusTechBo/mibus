using FluentValidation;
using FluentValidation.Results;
using MiBus.Domain;

namespace MiBus.Application.Common;

public sealed class ConflictException(string message) : Exception(message);

public sealed class ConcurrencyConflictException(Exception? innerException = null)
    : Exception("Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.", innerException);

public static class RequestErrors
{
    public const int MaxSearchLength = 100;

    public static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);

    public static void EnsureDefinedDirection(Direction? direction, string property = "dir")
    {
        if (direction is { } value && !Enum.IsDefined(value))
        {
            throw Invalid(property, "El sentido no es válido. Use Outbound (ida) o Inbound (vuelta).");
        }
    }

    public static string? SearchTerm(string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return null;
        }

        var term = q.Trim();
        return term.Length <= MaxSearchLength
            ? term.ToLowerInvariant()
            : throw Invalid("q", $"La búsqueda no puede tener más de {MaxSearchLength} caracteres.");
    }

    public static string CompactCode(string searchTerm) =>
        new([.. searchTerm.Where(character => !char.IsWhiteSpace(character) && character != '-')]);
}
