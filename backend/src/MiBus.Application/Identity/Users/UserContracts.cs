using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Persistence;
using MiBus.Domain.Identity;

namespace MiBus.Application.Identity.Users;

public sealed record UserResponse(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    UserStatus Status,
    bool MfaEnabled,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version)
{
    public static UserResponse From(User user, uint version) => new(
        user.Id,
        user.Email,
        user.FullName,
        user.Role,
        user.Status,
        user.TotpEnabledAt is not null,
        user.MustChangePassword,
        user.LastLoginAt,
        user.CreatedAt,
        user.UpdatedAt,
        version);
}

public sealed record CreateUserResponse(UserResponse User, string TemporaryPassword);

public sealed record TemporaryPasswordResponse(string TemporaryPassword);

public sealed record CreateUserRequest(string Email, string FullName, UserRole Role);

public sealed record UpdateUserRequest(
    string FullName,
    UserRole Role,
    UserStatus Status,
    [property: Description("La version que devolvió el GET del usuario.")] uint Version);

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(r => r.Email).UserEmail();
        RuleFor(r => r.FullName).UserFullName();
        RuleFor(r => r.Role).TenantRole();
    }
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(r => r.FullName).UserFullName();
        RuleFor(r => r.Role).TenantRole();
        RuleFor(r => r.Status).IsInEnum().WithMessage("El estado del usuario no es válido.");
        RuleFor(r => r.Version).VersionRequired();
    }
}

public static class UserRules
{
    public static IRuleBuilderOptions<T, string> UserEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese el correo.")
            .MaximumLength(EmailAddress.MaxLength).WithMessage($"El correo no puede tener más de {EmailAddress.MaxLength} caracteres.")
            .EmailAddress().WithMessage("El correo no es válido.");

    public static IRuleBuilderOptions<T, string> UserFullName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese el nombre.")
            .MaximumLength(User.FullNameMaxLength).WithMessage($"El nombre no puede tener más de {User.FullNameMaxLength} caracteres.");

    public static IRuleBuilderOptions<T, UserRole> TenantRole<T>(this IRuleBuilder<T, UserRole> rule) =>
        rule.Must(role => role is UserRole.TenantAdmin or UserRole.TenantOperator)
            .WithMessage("El rol debe ser TenantAdmin o TenantOperator.");
}
