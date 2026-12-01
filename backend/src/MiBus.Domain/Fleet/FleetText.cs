using MiBus.Domain.Common;

namespace MiBus.Domain.Fleet;

public static class FleetText
{
    public const int CiMaxLength = 20;
    public const int PhoneMaxLength = 20;
    public const int PlateMaxLength = 10;
    public const int InternalNumberMaxLength = 10;
    public const int LicenseNumberMaxLength = 20;
    public const int LicenseCategoryMaxLength = 10;

    public static string Ci(string? ci) =>
        DomainText.RequiredCode(ci, CiMaxLength, "el CI", CodeRule.LettersAndDigits);

    public static string? OptionalCi(string? ci) =>
        DomainText.OptionalCode(ci, CiMaxLength, "el CI", CodeRule.LettersAndDigits);

    public static string Phone(string? phone) =>
        DomainText.RequiredCode(phone, PhoneMaxLength, "el teléfono", CodeRule.FreeText);

    public static string? OptionalPhone(string? phone) =>
        DomainText.OptionalCode(phone, PhoneMaxLength, "el teléfono", CodeRule.FreeText);

    public static string Plate(string? plate) =>
        DomainText.RequiredCode(plate, PlateMaxLength, "la placa", CodeRule.LettersAndDigits);

    public static string InternalNumber(string? internalNumber) =>
        DomainText.RequiredCode(internalNumber, InternalNumberMaxLength, "el número interno", CodeRule.LettersAndDigits);

    public static string LicenseNumber(string? licenseNumber) =>
        DomainText.RequiredCode(licenseNumber, LicenseNumberMaxLength, "el número de licencia", CodeRule.Identifier);

    public static string LicenseCategory(string? licenseCategory) =>
        DomainText.RequiredCode(licenseCategory, LicenseCategoryMaxLength, "la categoría de la licencia", CodeRule.FreeText);
}
