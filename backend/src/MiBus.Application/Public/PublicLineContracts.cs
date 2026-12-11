using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Common;
using MiBus.Application.Geography;
using MiBus.Domain;
using MiBus.Domain.Fares;

namespace MiBus.Application.Public;

public sealed record FindPublicLinesQuery(double? Lat = null, double? Lng = null, int? RadiusM = null, string? Q = null);

[Description(
    "toName: el último punto de referencia de la ruta publicada de ese sentido (el de mayor avance; si empatan, el último por " +
    "nombre), para mostrar «hacia La Cancha». null si la ruta no tiene puntos de referencia.")]
public sealed record PublicLineDirectionResponse(Direction Direction, int? DistanceM, string? ToName);

public sealed record PublicLineSummaryResponse(
    Guid Id,
    string Code,
    string Name,
    string Color,
    string CentralName,
    IReadOnlyList<PublicLineDirectionResponse> Directions);

public sealed record PublicLandmarkResponse(string Name, PointGeometry Point, int ProgressM);

[Description(
    "fromName y toName: el primer y el último punto de referencia de la ruta por avance (si empatan, por nombre); null si la " +
    "ruta no tiene puntos de referencia.")]
public sealed record PublicRouteResponse(
    Guid Id,
    Direction Direction,
    int Version,
    int LengthM,
    LineStringGeometry Geometry,
    IReadOnlyList<PublicLandmarkResponse> Landmarks,
    string? FromName,
    string? ToName);

public sealed record PublicLineDetailResponse(
    Guid Id,
    string Code,
    string Name,
    string Color,
    string CentralName,
    IReadOnlyList<PublicRouteResponse> Routes,
    PublicLineFaresResponse Fares);

public sealed record PublicZoneResponse(Guid Id, string Name);

[Description("Montos en centavos (300 = Bs 3,00). null = por definir (el pasajero ve «Bs —»).")]
public sealed record PublicFareAmountsResponse(int General, int? Student, int? Senior);

[Description("Tramo simétrico entre dos zonas: el mismo monto rige de origen a destino y de destino a origen.")]
public sealed record PublicFareSegmentResponse(
    PublicZoneResponse OriginZone,
    PublicZoneResponse DestinationZone,
    PublicFareAmountsResponse Amounts);

public sealed record PublicFareCategoryResponse(PassengerCategory Category, FareCalculation Calculation, int? DiscountPercent);

public sealed record PublicFareTableResponse(
    int Version,
    DateTimeOffset EffectiveFrom,
    IReadOnlyList<PublicFareCategoryResponse> Categories,
    IReadOnlyList<PublicFareSegmentResponse> Segments);

[Description("current: tarifa vigente (null si la línea aún no tiene). scheduled: tarifa programada que regirá desde su effectiveFrom.")]
public sealed record PublicLineFaresResponse(PublicFareTableResponse? Current, PublicFareTableResponse? Scheduled);

public sealed record PublicFareQuoteQuery(double? FromLat = null, double? FromLng = null, double? ToLat = null, double? ToLng = null);

[Description(
    "Sugerencia de tramo según la tarifa vigente: la zona se deduce del punto y en la frontera entre zonas puede no ser exacta. " +
    "originZone/destinationZone son null si el punto no está en ninguna zona de la tarifa. Sin destino, segments lista los " +
    "tramos posibles desde la zona de origen; con destino, segment es el tramo encontrado (null si no está definido).")]
public sealed record PublicFareQuoteResponse(
    int? FareVersion,
    PublicZoneResponse? OriginZone,
    PublicZoneResponse? DestinationZone,
    PublicFareSegmentResponse? Segment,
    IReadOnlyList<PublicFareSegmentResponse> Segments);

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

public sealed class PublicFareQuoteQueryValidator : AbstractValidator<PublicFareQuoteQuery>
{
    public PublicFareQuoteQueryValidator()
    {
        RuleFor(q => q.FromLat).NotNull().WithMessage("Envíe la ubicación de origen (fromLat y fromLng).");
        RuleFor(q => q.FromLng).NotNull().WithMessage("Envíe la ubicación de origen (fromLat y fromLng).");
        RuleFor(q => q)
            .Must(q => q.ToLat.HasValue == q.ToLng.HasValue)
            .OverridePropertyName("toLat")
            .WithMessage("Envíe toLat y toLng juntos.");
        RuleFor(q => q.FromLat).InclusiveBetween(-90, 90).WithMessage("La latitud debe estar entre -90 y 90.");
        RuleFor(q => q.ToLat).InclusiveBetween(-90, 90).WithMessage("La latitud debe estar entre -90 y 90.");
        RuleFor(q => q.FromLng).InclusiveBetween(-180, 180).WithMessage("La longitud debe estar entre -180 y 180.");
        RuleFor(q => q.ToLng).InclusiveBetween(-180, 180).WithMessage("La longitud debe estar entre -180 y 180.");
    }
}
