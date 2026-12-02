using System.Globalization;
using System.Text;

namespace MiBus.Domain.Common;

public static class DomainText
{
    public static string RequiredName(string? value, int maxLength, string label) =>
        OptionalName(value, maxLength, label) ?? throw new DomainException($"Ingrese {label}.");

    public static string? OptionalName(string? value, int maxLength, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var collapsed = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return EnsureMaxLength(collapsed, maxLength, label);
    }

    public static string RequiredCode(string? value, int maxLength, string label, CodeRule rule) =>
        OptionalCode(value, maxLength, label, rule) ?? throw new DomainException($"Ingrese {label}.");

    public static string? OptionalCode(string? value, int maxLength, string label, CodeRule rule)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character) || (rule == CodeRule.LettersAndDigits && character == '-'))
            {
                continue;
            }

            var upper = char.ToUpperInvariant(character);
            if (!IsAllowed(upper, rule))
            {
                throw new DomainException(InvalidCharactersMessage(label, rule));
            }

            builder.Append(upper);
        }

        if (builder.Length == 0)
        {
            throw new DomainException($"Ingrese {label}.");
        }

        return EnsureMaxLength(builder.ToString(), maxLength, label);
    }

    private static bool IsAllowed(char character, CodeRule rule) => rule switch
    {
        CodeRule.LettersAndDigits => char.IsAsciiLetterOrDigit(character),
        CodeRule.Identifier => char.IsAsciiLetterOrDigit(character) || character == '-',
        _ => !char.IsControl(character),
    };

    private static string InvalidCharactersMessage(string label, CodeRule rule) => rule switch
    {
        CodeRule.LettersAndDigits => $"{Capitalize(label)} solo puede tener letras y números.",
        CodeRule.Identifier => $"{Capitalize(label)} solo puede tener letras, números y guiones.",
        _ => $"{Capitalize(label)} tiene caracteres no válidos.",
    };

    private static string EnsureMaxLength(string value, int maxLength, string label) =>
        value.Length <= maxLength
            ? value
            : throw new DomainException($"{Capitalize(label)} no puede tener más de {maxLength} caracteres.");

    private static string Capitalize(string label) =>
        label.Length == 0 ? label : char.ToUpper(label[0], CultureInfo.InvariantCulture) + label[1..];
}

public enum CodeRule
{
    LettersAndDigits,

    Identifier,

    FreeText,
}
