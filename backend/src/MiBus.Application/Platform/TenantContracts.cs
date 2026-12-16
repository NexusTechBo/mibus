using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Identity.Users;
using MiBus.Application.Persistence;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;

namespace MiBus.Application.Platform;

public sealed record TenantResponse(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public sealed record TenantAdminSummary(Guid Id, string Email, string FullName, UserStatus Status, bool MfaEnabled);

public sealed record TenantDetailResponse(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status,
    IReadOnlyList<TenantAdminSummary> Admins,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public sealed record CreateTenantResponse(TenantResponse Tenant, UserResponse Admin, string AdminTemporaryPassword);

public sealed record TenantAdminRequest(string Email, string FullName);

public sealed record CreateTenantRequest(string Name, string Slug, TenantAdminRequest Admin);

public sealed record UpdateTenantRequest(
    string Name,
    TenantStatus Status,
    [property: Description("La version que devolvió el GET de la central.")] uint Version);

public sealed class TenantAdminRequestValidator : AbstractValidator<TenantAdminRequest>
{
    public TenantAdminRequestValidator()
    {
        RuleFor(r => r.Email).UserEmail();
        RuleFor(r => r.FullName).UserFullName();
    }
}

public sealed class CreateTenantRequestValidator : AbstractValidator<CreateTenantRequest>
{
    public CreateTenantRequestValidator()
    {
        RuleFor(r => r.Name).TenantName();
        RuleFor(r => r.Slug)
            .NotEmpty().WithMessage("Ingrese el identificador de la central.")
            .MaximumLength(Tenant.SlugMaxLength)
            .WithMessage($"El identificador de la central no puede tener más de {Tenant.SlugMaxLength} caracteres.")
            .Matches("^\\s*[A-Za-z0-9]+(-[A-Za-z0-9]+)*\\s*$")
            .WithMessage("El identificador de la central solo puede tener letras minúsculas, números y guiones entre palabras.");
        RuleFor(r => r.Admin).NotNull().WithMessage("Ingrese los datos del administrador.")
            .SetValidator(new TenantAdminRequestValidator());
    }
}

public sealed class UpdateTenantRequestValidator : AbstractValidator<UpdateTenantRequest>
{
    public UpdateTenantRequestValidator()
    {
        RuleFor(r => r.Name).TenantName();
        RuleFor(r => r.Status).IsInEnum().WithMessage("El estado de la central no es válido.");
        RuleFor(r => r.Version).VersionRequired();
    }
}

internal static class TenantRules
{
    public static IRuleBuilderOptions<T, string> TenantName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese el nombre de la central.")
            .MaximumLength(Tenant.NameMaxLength).WithMessage($"El nombre de la central no puede tener más de {Tenant.NameMaxLength} caracteres.");
}
