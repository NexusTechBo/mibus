using FluentValidation;
using MiBus.Application.Common;
using MiBus.Application.Geography;
using MiBus.Domain;

namespace MiBus.Application.Public;

public sealed record FindPublicLinesQuery(double? Lat = null, double? Lng = null, int? RadiusM = null, string? Q = null);

public sealed record PublicLineDirectionResponse(Direction Direction, int? DistanceM);

public sealed record PublicLineSummaryResponse(
    Guid Id,
    string Code,
    string Name,
    string Color,
    string CentralName,
    IReadOnlyList<PublicLineDirectionResponse> Directions);

public sealed record PublicLandmarkResponse(string Name, PointGeometry Point, int ProgressM);

public sealed record PublicRouteResponse(
    Direction Direction,
    int Version,
    int LengthM,
    LineStringGeometry Geometry,
    IReadOnlyList<PublicLandmarkResponse> Landmarks);

public sealed record PublicLineDetailResponse(
    Guid Id,
    string Code,
    string Name,
    string Color,
    string CentralName,
    IReadOnlyList<PublicRouteResponse> Routes);

public sealed class FindPublicLinesQueryValidator : AbstractValidator<FindPublicLinesQuery>
{
    public FindPublicLinesQueryValidator()
    {
        RuleFor(q => q)
            .Must(q => q.Lat.HasValue == q.Lng.HasValue)
            .OverridePropertyName("lat")
            .WithMessage("Envíe lat y lng juntos.");
        RuleFor(q => q)
            .Must(q => q.Lat.HasValue || q.Lng.HasValue || !string.IsNullOrWhiteSpace(q.Q))
            .OverridePropertyName("q")
            .WithMessage("Envíe una ubicación (lat y lng) o un texto de búsqueda (q).");
        RuleFor(q => q.Lat).InclusiveBetween(-90, 90).WithMessage("La latitud debe estar entre -90 y 90.");
        RuleFor(q => q.Lng).InclusiveBetween(-180, 180).WithMessage("La longitud debe estar entre -180 y 180.");
        RuleFor(q => q.RadiusM)
            .InclusiveBetween(1, PublicLineService.MaxRadiusM)
            .WithMessage($"El radio debe estar entre 1 y {PublicLineService.MaxRadiusM} metros.");
        RuleFor(q => q.Q)
            .MaximumLength(RequestErrors.MaxSearchLength)
            .WithMessage($"La búsqueda no puede tener más de {RequestErrors.MaxSearchLength} caracteres.");
    }
}
