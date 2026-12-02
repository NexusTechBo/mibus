using FluentValidation;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;

namespace MiBus.Application.Identity.Login.Contracts;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email)
            .NotEmpty().WithMessage("Ingrese el correo.")
            .MaximumLength(EmailAddress.MaxLength).WithMessage($"El correo no puede tener más de {EmailAddress.MaxLength} caracteres.");
        RuleFor(r => r.Password)
            .NotEmpty().WithMessage("Ingrese la contraseña.")
            .MaximumLength(PasswordPolicy.MaxLength).WithMessage(PasswordPolicy.TooLongMessage);
    }
}

public sealed class MfaLoginRequestValidator : AbstractValidator<MfaLoginRequest>
{
    public MfaLoginRequestValidator()
    {
        RuleFor(r => r.ChallengeToken).ChallengeToken();
        RuleFor(r => r.Code)
            .Must((request, code) => string.IsNullOrWhiteSpace(code) != string.IsNullOrWhiteSpace(request.RecoveryCode))
            .WithMessage("Ingrese el código de verificación o un código de recuperación, solo uno de los dos.");
        RuleFor(r => r.Code).TotpCode().When(r => !string.IsNullOrWhiteSpace(r.Code));
        RuleFor(r => r.RecoveryCode)
            .Must(code => RecoveryCodes.Normalize(code!).Length == RecoveryCodes.Length)
            .WithMessage($"El código de recuperación debe tener {RecoveryCodes.Length} caracteres.")
            .When(r => !string.IsNullOrWhiteSpace(r.RecoveryCode));
    }
}

public sealed class MfaSetupRequestValidator : AbstractValidator<MfaSetupRequest>
{
    public MfaSetupRequestValidator() => RuleFor(r => r.ChallengeToken).ChallengeToken();
}

public sealed class MfaConfirmRequestValidator : AbstractValidator<MfaConfirmRequest>
{
    public MfaConfirmRequestValidator()
    {
        RuleFor(r => r.ChallengeToken).ChallengeToken();
        RuleFor(r => r.Code).TotpCode();
    }
}

public sealed class InitialPasswordRequestValidator : AbstractValidator<InitialPasswordRequest>
{
    public InitialPasswordRequestValidator()
    {
        RuleFor(r => r.ChallengeToken).ChallengeToken();
        RuleFor(r => r.NewPassword).NewPassword();
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword)
            .NotEmpty().WithMessage("Ingrese la contraseña actual.")
            .MaximumLength(PasswordPolicy.MaxLength).WithMessage(PasswordPolicy.TooLongMessage);
        RuleFor(r => r.NewPassword).NewPassword();
    }
}

public sealed class RegenerateRecoveryCodesRequestValidator : AbstractValidator<RegenerateRecoveryCodesRequest>
{
    public RegenerateRecoveryCodesRequestValidator() => RuleFor(r => r.Code).TotpCode();
}

public sealed class DriverLoginRequestValidator : AbstractValidator<DriverLoginRequest>
{
    public const int PinLength = 6;

    public DriverLoginRequestValidator()
    {
        RuleFor(r => r.Ci)
            .NotEmpty().WithMessage("Ingrese el CI.")
            .MaximumLength(FleetText.CiMaxLength * 2).WithMessage("El CI no es válido.");
        RuleFor(r => r.Pin)
            .NotEmpty().WithMessage("Ingrese el PIN.")
            .Must(pin => pin.Length == PinLength && pin.All(char.IsAsciiDigit))
            .WithMessage($"El PIN debe tener {PinLength} dígitos.");
        RuleFor(r => r.DeviceId).DeviceId();
        RuleFor(r => r.DeviceModel)
            .MaximumLength(Driver.DeviceModelMaxLength)
            .WithMessage($"El modelo del dispositivo no puede tener más de {Driver.DeviceModelMaxLength} caracteres.");
        RuleFor(r => r.TenantSlug)
            .MaximumLength(Tenant.SlugMaxLength)
            .WithMessage($"El identificador de la central no puede tener más de {Tenant.SlugMaxLength} caracteres.");
    }
}

public sealed class DriverRefreshRequestValidator : AbstractValidator<DriverRefreshRequest>
{
    public DriverRefreshRequestValidator()
    {
        RuleFor(r => r.RefreshToken).RefreshToken();
        RuleFor(r => r.DeviceId).DeviceId();
    }
}

public sealed class DriverLogoutRequestValidator : AbstractValidator<DriverLogoutRequest>
{
    public DriverLogoutRequestValidator() => RuleFor(r => r.RefreshToken).RefreshToken();
}

internal static class IdentityRules
{
    private const int MaxChallengeTokenLength = 4096;
    private const int MaxRefreshTokenLength = 128;

    public static IRuleBuilderOptions<T, string> ChallengeToken<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Falta el token de verificación.")
            .MaximumLength(MaxChallengeTokenLength).WithMessage("El token de verificación no es válido.");

    public static IRuleBuilderOptions<T, string> RefreshToken<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Falta el token de renovación.")
            .MaximumLength(MaxRefreshTokenLength).WithMessage("El token de renovación no es válido.");

    public static IRuleBuilderOptions<T, string?> TotpCode<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(Identity.TotpCode.IsWellFormed).WithMessage($"El código debe tener {Identity.TotpCode.Length} dígitos.");

    public static IRuleBuilderOptions<T, string> DeviceId<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Falta el identificador del dispositivo.")
            .MaximumLength(Driver.DeviceIdMaxLength)
            .WithMessage($"El identificador del dispositivo no puede tener más de {Driver.DeviceIdMaxLength} caracteres.");

    public static IRuleBuilderOptions<T, string> NewPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese la nueva contraseña.")
            .MinimumLength(PasswordPolicy.MinLength).WithMessage(PasswordPolicy.TooShortMessage)
            .MaximumLength(PasswordPolicy.MaxLength).WithMessage(PasswordPolicy.TooLongMessage);
}
