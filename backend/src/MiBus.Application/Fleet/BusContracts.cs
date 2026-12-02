using FluentValidation;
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
    DateTimeOffset UpdatedAt);

public sealed record SaveBusRequest(
    Guid LineId,
    string Plate,
    string InternalNumber,
    VehicleType VehicleType,
    int Capacity,
    BusStatus Status,
    Guid? OwnerId = null);

public sealed class SaveBusRequestValidator : AbstractValidator<SaveBusRequest>
{
    public SaveBusRequestValidator()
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
