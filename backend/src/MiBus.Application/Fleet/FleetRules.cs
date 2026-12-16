using System.Globalization;
using FluentValidation;
using MiBus.Domain.Fleet;

namespace MiBus.Application.Fleet;

internal static class FleetRules
{
    private const int RawCodeAllowance = 2;

    public static IRuleBuilderOptions<T, uint> VersionRequired<T>(this IRuleBuilder<T, uint> rule) =>
        rule.NotEqual(0u).WithMessage("Falta la versión del registro. Vuelva a cargarlo e intente de nuevo.");

    public static IRuleBuilderOptions<T, string> PersonName<T>(this IRuleBuilder<T, string> rule, string label, int maxLength) =>
        rule.NotEmpty().WithMessage($"Ingrese {label}.")
            .MaximumLength(maxLength).WithMessage($"{Capitalize(label)} no puede tener más de {maxLength} caracteres.");

    public static IRuleBuilderOptions<T, string> Ci<T>(this IRuleBuilder<T, string> rule) =>
        Code(rule, "el CI", FleetText.CiMaxLength);

    public static IRuleBuilderOptions<T, string> Phone<T>(this IRuleBuilder<T, string> rule) =>
        Code(rule, "el teléfono", FleetText.PhoneMaxLength);

    public static IRuleBuilderOptions<T, string> Plate<T>(this IRuleBuilder<T, string> rule) =>
        Code(rule, "la placa", FleetText.PlateMaxLength);

    public static IRuleBuilderOptions<T, string> InternalNumber<T>(this IRuleBuilder<T, string> rule) =>
        Code(rule, "el número interno", FleetText.InternalNumberMaxLength);

    public static IRuleBuilderOptions<T, string> LicenseNumber<T>(this IRuleBuilder<T, string> rule) =>
        Code(rule, "el número de licencia", FleetText.LicenseNumberMaxLength);

    public static IRuleBuilderOptions<T, string> LicenseCategory<T>(this IRuleBuilder<T, string> rule) =>
        Code(rule, "la categoría de la licencia", FleetText.LicenseCategoryMaxLength);

    private static IRuleBuilderOptions<T, string> Code<T>(IRuleBuilder<T, string> rule, string label, int maxLength) =>
        rule.NotEmpty().WithMessage($"Ingrese {label}.")
            .MaximumLength(maxLength * RawCodeAllowance).WithMessage($"{Capitalize(label)} no puede tener más de {maxLength} caracteres.");

    private static string Capitalize(string label) =>
        char.ToUpper(label[0], CultureInfo.InvariantCulture) + label[1..];
}
