using System.Text.RegularExpressions;
using MiBus.Domain.Common;

namespace MiBus.Domain.Tenancy;

public sealed partial class Line : Entity, ITenantOwned
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 120;
    public const int ColorLength = 7;

    private Line()
    {
    }

    public Guid TenantId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Color { get; private set; } = string.Empty;

    public bool Active { get; private set; }

    public static Line Create(string code, string name, string color)
    {
        var line = new Line { Active = true };
        line.Update(code, name, color);
        return line;
    }

    public void Update(string code, string name, string color)
    {
        Code = DomainText.RequiredCode(code, CodeMaxLength, "el código de la línea", CodeRule.LettersAndDigits);
        Name = DomainText.RequiredName(name, NameMaxLength, "el nombre de la línea");
        Color = NormalizeColor(color);
    }

    public void Activate() => Active = true;

    public void Deactivate() => Active = false;

    public static string NormalizeColor(string? color)
    {
        var normalized = (color ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length > 0 && normalized[0] != '#')
        {
            normalized = "#" + normalized;
        }

        return ColorPattern().IsMatch(normalized)
            ? normalized
            : throw new DomainException("El color debe tener el formato #RRGGBB.");
    }

    [GeneratedRegex("^#[0-9A-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();
}
