using System.Text.RegularExpressions;
using MiBus.Domain.Common;

namespace MiBus.Domain.Tenancy;

public sealed partial class Tenant : Entity
{
    public const int NameMaxLength = 120;
    public const int SlugMaxLength = 60;

    private Tenant()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public TenantStatus Status { get; private set; }

    public static Tenant Create(string name, string slug) => new()
    {
        Name = DomainText.RequiredName(name, NameMaxLength, "el nombre de la central"),
        Slug = NormalizeSlug(slug),
        Status = TenantStatus.Active,
    };

    public void Rename(string name) =>
        Name = DomainText.RequiredName(name, NameMaxLength, "el nombre de la central");

    public void Suspend()
    {
        if (Status == TenantStatus.Suspended)
        {
            throw new DomainException("La central ya está suspendida.");
        }

        Status = TenantStatus.Suspended;
    }

    public void Reactivate()
    {
        if (Status == TenantStatus.Active)
        {
            throw new DomainException("La central ya está activa.");
        }

        Status = TenantStatus.Active;
    }

    public static string NormalizeSlug(string? slug)
    {
        var normalized = (slug ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            throw new DomainException("Ingrese el identificador de la central.");
        }

        if (normalized.Length > SlugMaxLength)
        {
            throw new DomainException($"El identificador de la central no puede tener más de {SlugMaxLength} caracteres.");
        }

        if (!SlugPattern().IsMatch(normalized))
        {
            throw new DomainException("El identificador de la central solo puede tener letras minúsculas, números y guiones entre palabras.");
        }

        return normalized;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();
}
