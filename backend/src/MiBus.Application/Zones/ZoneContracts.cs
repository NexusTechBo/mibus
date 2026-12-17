using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Persistence;
using MiBus.Domain.Zones;

namespace MiBus.Application.Zones;

public interface IZoneFields
{
    string Name { get; }

    PolygonGeometry Geometry { get; }
}

public sealed record CreateZoneRequest(string Name, PolygonGeometry Geometry) : IZoneFields;

public sealed record UpdateZoneRequest(
    string Name,
    PolygonGeometry Geometry,
    [property: Description("La version que devolvió el GET de la zona.")] uint Version) : IZoneFields;

public sealed record ZoneResponse(
    Guid Id,
    string Name,
    ZoneStatus Status,
    PolygonGeometry Geometry,
    int AreaM2,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public abstract class ZoneFieldsValidator<T> : AbstractValidator<T>
    where T : IZoneFields
{
    protected ZoneFieldsValidator()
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

public sealed class CreateZoneRequestValidator : ZoneFieldsValidator<CreateZoneRequest>;

public sealed class UpdateZoneRequestValidator : ZoneFieldsValidator<UpdateZoneRequest>
{
    public UpdateZoneRequestValidator()
    {
        RuleFor(z => z.Version).VersionRequired();
    }
}
