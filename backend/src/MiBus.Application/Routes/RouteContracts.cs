using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Persistence;
using MiBus.Domain;
using MiBus.Domain.Routes;

namespace MiBus.Application.Routes;

public sealed record RouteLandmarkInput(string Name, PointGeometry Point);

public sealed record CreateRouteRequest(
    Guid LineId,
    Direction Direction,
    LineStringInput Geometry,
    IReadOnlyList<RouteLandmarkInput>? Landmarks = null);

public sealed record UpdateRouteRequest(
    LineStringInput Geometry,
    [property: Description(ConcurrencyToken.Description)] uint RowVersion,
    IReadOnlyList<RouteLandmarkInput>? Landmarks = null);

public sealed record PublishRouteRequest([property: Description(ConcurrencyToken.Description)] uint RowVersion);

public sealed record RouteSummaryResponse(
    Guid Id,
    Guid LineId,
    string LineCode,
    Direction Direction,
    int Version,
    RouteStatus Status,
    int LengthM,
    int LandmarkCount,
    string? PublishedByName,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RouteLandmarkResponse(Guid Id, string Name, PointGeometry Point, int ProgressM);

[Description("Advertencia que no impide guardar ni publicar la ruta. code: self-intersection | endpoints-apart.")]
public sealed record RouteWarning(string Code, string Message);

public sealed record RouteResponse(
    Guid Id,
    Guid LineId,
    string LineCode,
    Direction Direction,
    int Version,
    RouteStatus Status,
    int LengthM,
    LineStringGeometry Geometry,
    IReadOnlyList<RouteLandmarkResponse> Landmarks,
    IReadOnlyList<RouteWarning> Warnings,
    Guid? PublishedBy,
    string? PublishedByName,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint RowVersion);

public sealed record PublishRouteResponse(RouteResponse Route, IReadOnlyList<RouteWarning> Warnings);

public sealed class CreateRouteRequestValidator : AbstractValidator<CreateRouteRequest>
{
    public CreateRouteRequestValidator()
    {
        RuleFor(r => r.LineId).NotEmpty().WithMessage("Seleccione la línea de la ruta.");
        RuleFor(r => r.Direction).IsInEnum().WithMessage("El sentido de la ruta no es válido.");
        RuleFor(r => r.Geometry).RouteGeometry();
        RuleFor(r => r.Landmarks).RouteLandmarks();
        RuleForEach(r => r.Landmarks)
            .NotNull().WithMessage("Cada punto de referencia debe tener nombre y ubicación.")
            .SetValidator(new RouteLandmarkInputValidator());
    }
}

public sealed class UpdateRouteRequestValidator : AbstractValidator<UpdateRouteRequest>
{
    public UpdateRouteRequestValidator()
    {
        RuleFor(r => r.RowVersion).VersionRequired();
        RuleFor(r => r.Geometry).RouteGeometry();
        RuleFor(r => r.Landmarks).RouteLandmarks();
        RuleForEach(r => r.Landmarks)
            .NotNull().WithMessage("Cada punto de referencia debe tener nombre y ubicación.")
            .SetValidator(new RouteLandmarkInputValidator());
    }
}

public sealed class PublishRouteRequestValidator : AbstractValidator<PublishRouteRequest>
{
    public PublishRouteRequestValidator()
    {
        RuleFor(r => r.RowVersion).VersionRequired();
    }
}

public sealed class RouteLandmarkInputValidator : AbstractValidator<RouteLandmarkInput>
{
    public RouteLandmarkInputValidator()
    {
        RuleFor(l => l.Name)
            .NotEmpty().WithMessage("Ingrese el nombre del punto de referencia.")
            .MaximumLength(RouteLandmark.NameMaxLength)
            .WithMessage($"El nombre del punto de referencia no puede tener más de {RouteLandmark.NameMaxLength} caracteres.");
        RuleFor(l => l.Point)
            .Must(point => GeoJsonGeometry.IsValidPosition(point?.Coordinates))
            .WithMessage("La ubicación del punto de referencia no es una posición [lng, lat] válida.");
    }
}

internal static class RouteRules
{
    public static IRuleBuilderOptions<T, LineStringInput> RouteGeometry<T>(this IRuleBuilder<T, LineStringInput> rule) =>
        rule.NotNull().WithMessage("Envíe el recorrido de la ruta.")
            .Must(geometry => geometry is null || GeoJsonGeometry.PositionsOf(geometry) is not null)
            .WithMessage("Envíe el recorrido como GeoJSON LineString o un Feature con un LineString.")
            .Must(geometry => GeoJsonGeometry.PositionsOf(geometry) is not { } positions || positions.Count <= RoutePlanner.MaxVertices)
            .WithMessage($"La ruta puede tener como máximo {RoutePlanner.MaxVertices} puntos.");

    public static IRuleBuilderOptions<T, IReadOnlyList<RouteLandmarkInput>?> RouteLandmarks<T>(
        this IRuleBuilder<T, IReadOnlyList<RouteLandmarkInput>?> rule) =>
        rule.Must(landmarks => landmarks is null || landmarks.Count <= Route.MaxLandmarks)
            .WithMessage($"Una ruta puede tener como máximo {Route.MaxLandmarks} puntos de referencia.");
}
