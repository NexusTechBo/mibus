using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Domain.Zones;

namespace MiBus.Application.Zones;

public sealed record SaveZoneRequest(string Name, PolygonGeometry Geometry);

public sealed record ZoneResponse(
    Guid Id,
    string Name,
    ZoneStatus Status,
    PolygonGeometry Geometry,
    int AreaM2,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed class SaveZoneRequestValidator : AbstractValidator<SaveZoneRequest>
{
    public SaveZoneRequestValidator()
    {
        RuleFor(z => z.Name)
            .NotEmpty().WithMessage("Ingrese el nombre de la zona.")
            .MaximumLength(Zone.NameMaxLength)
            .WithMessage($"El nombre de la zona no puede tener más de {Zone.NameMaxLength} caracteres.");
        RuleFor(z => z.Geometry)
            .NotNull().WithMessage("Envíe el límite de la zona como GeoJSON Polygon.")
            .Must(geometry => geometry?.Coordinates is not { Count: > 0 } rings || rings.Count == 1)
            .WithMessage("La zona debe ser un solo polígono sin huecos (un anillo exterior).")
            .Must(geometry => geometry?.Coordinates is not [{ } ring] || ring.Count <= ZonePlanner.MaxVertices + 1)
            .WithMessage($"El límite de la zona puede tener como máximo {ZonePlanner.MaxVertices} puntos.");
    }
}
