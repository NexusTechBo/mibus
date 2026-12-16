using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Persistence;
using MiBus.Domain;
using MiBus.Domain.Fleet;

namespace MiBus.Application.Fleet;

public sealed record BusResponse(
    Guid Id,
    Guid LineId,
    string LineCode,
    Guid? OwnerId,
    string? OwnerName,
    string Plate,
    string InternalNumber,
    VehicleType VehicleType,
    int Capacity,
    BusStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description("Turno activo del bus; null si el bus no está en turno.")] BusActiveShiftResponse? ActiveShift,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public sealed record BusActiveShiftResponse(
    Guid Id,
    Guid DriverId,
    string DriverName,
    [property: Description("Sentido de la vuelta en curso.")] Direction Direction,
    DateTimeOffset StartedAt);

public interface IBusFields
{
    Guid LineId { get; }

    string Plate { get; }

    string InternalNumber { get; }

    VehicleType VehicleType { get; }

    int Capacity { get; }

    BusStatus Status { get; }

    Guid? OwnerId { get; }
}

public sealed record SaveBusRequest(
    Guid LineId,
    string Plate,
    string InternalNumber,
    VehicleType VehicleType,
    int Capacity,
    BusStatus Status,
    Guid? OwnerId = null) : IBusFields;

public sealed record UpdateBusRequest(
    Guid LineId,
    string Plate,
    string InternalNumber,
    VehicleType VehicleType,
    int Capacity,
    BusStatus Status,
    [property: Description("La version que devolvió el GET del bus.")] uint Version,
    Guid? OwnerId = null) : IBusFields;

public abstract class BusFieldsValidator<T> : AbstractValidator<T>
    where T : IBusFields
{
    protected BusFieldsValidator()
    {
        RuleFor(r => r.LineId).NotEmpty().WithMessage("Seleccione la línea del bus.");
        RuleFor(r => r.OwnerId).NotEqual(Guid.Empty).WithMessage("El propietario no es válido.");
        RuleFor(r => r.Plate).Plate();
        RuleFor(r => r.InternalNumber).InternalNumber();
        RuleFor(r => r.VehicleType).IsInEnum().WithMessage("El tipo de vehículo no es válido.");
        RuleFor(r => r.Capacity)
            .InclusiveBetween(Bus.MinCapacity, Bus.MaxCapacity)
            .WithMessage($"La capacidad debe estar entre {Bus.MinCapacity} y {Bus.MaxCapacity} pasajeros.");
        RuleFor(r => r.Status).IsInEnum().WithMessage("El estado del bus no es válido.");
    }
}

public sealed class SaveBusRequestValidator : BusFieldsValidator<SaveBusRequest>;

public sealed class UpdateBusRequestValidator : BusFieldsValidator<UpdateBusRequest>
{
    public UpdateBusRequestValidator()
    {
        RuleFor(r => r.Version).VersionRequired();
    }
}
