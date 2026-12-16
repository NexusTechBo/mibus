using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Persistence;
using MiBus.Domain.Fleet;

namespace MiBus.Application.Fleet;

public sealed record DriverResponse(
    Guid Id,
    string FullName,
    string Ci,
    string Phone,
    string LicenseNumber,
    string LicenseCategory,
    DateOnly LicenseExpiresOn,
    DriverStatus Status,
    bool HasDevice,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public sealed record DriverDevice(string? Model, DateTimeOffset BoundAt);

public sealed record DriverDetailResponse(
    Guid Id,
    string FullName,
    string Ci,
    string Phone,
    string LicenseNumber,
    string LicenseCategory,
    DateOnly LicenseExpiresOn,
    DriverStatus Status,
    DriverDevice? Device,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public sealed record CreateDriverResponse(DriverDetailResponse Driver, string Pin);

public sealed record DriverPinResponse(string Pin);

public sealed record CreateDriverRequest(
    string FullName,
    string Ci,
    string Phone,
    string LicenseNumber,
    string LicenseCategory,
    DateOnly LicenseExpiresOn);

public sealed record UpdateDriverRequest(
    string FullName,
    string Ci,
    string Phone,
    string LicenseNumber,
    string LicenseCategory,
    DateOnly LicenseExpiresOn,
    DriverStatus Status,
    [property: Description("La version que devolvió el GET del chofer.")] uint Version);

public sealed class CreateDriverRequestValidator : AbstractValidator<CreateDriverRequest>
{
    public CreateDriverRequestValidator()
    {
        RuleFor(r => r.FullName).PersonName("el nombre del chofer", Driver.FullNameMaxLength);
        RuleFor(r => r.Ci).Ci();
        RuleFor(r => r.Phone).Phone();
        RuleFor(r => r.LicenseNumber).LicenseNumber();
        RuleFor(r => r.LicenseCategory).LicenseCategory();
        RuleFor(r => r.LicenseExpiresOn).NotEmpty().WithMessage("Ingrese la fecha de vencimiento de la licencia.");
    }
}

public sealed class UpdateDriverRequestValidator : AbstractValidator<UpdateDriverRequest>
{
    public UpdateDriverRequestValidator()
    {
        RuleFor(r => r.FullName).PersonName("el nombre del chofer", Driver.FullNameMaxLength);
        RuleFor(r => r.Ci).Ci();
        RuleFor(r => r.Phone).Phone();
        RuleFor(r => r.LicenseNumber).LicenseNumber();
        RuleFor(r => r.LicenseCategory).LicenseCategory();
        RuleFor(r => r.LicenseExpiresOn).NotEmpty().WithMessage("Ingrese la fecha de vencimiento de la licencia.");
        RuleFor(r => r.Status).IsInEnum().WithMessage("El estado del chofer no es válido.");
        RuleFor(r => r.Version).VersionRequired();
    }
}
