using FluentValidation;
using FluentValidation.Results;

namespace MiBus.Application.Common;

public sealed class ConflictException(string message) : Exception(message);

public static class RequestErrors
{
    public const int MaxSearchLength = 100;

    public static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);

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
