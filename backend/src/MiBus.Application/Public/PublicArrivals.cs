using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using Microsoft.Extensions.Options;

namespace MiBus.Application.Public;

public sealed record PublicArrivalsQuery(double? Lat = null, double? Lng = null, int? RadiusM = null);

[Description(
    "Líneas más cercanas al pasajero (como máximo 10, ordenadas por distancia) con el próximo bus de cada sentido. liveAvailable " +
    "es false si la ubicación en vivo no está disponible: entonces busesInService y nextBus llegan en null.")]
public sealed record PublicArrivalsResponse(DateTimeOffset ComputedAt, bool LiveAvailable, IReadOnlyList<PublicArrivalLineResponse> Lines);

public sealed record PublicArrivalLineResponse(
    Guid LineId,
    string Code,
    string Name,
    string Color,
    string CentralName,
    IReadOnlyList<PublicArrivalDirectionResponse> Directions);

[Description(
    "Un sentido con una ruta publicada a radiusM metros o menos del pasajero. toName: último punto de referencia de la ruta. " +
    "busesInService: buses de ese sentido que reportaron en los últimos 2 min (null sin ubicación en vivo). nextBus: null si no " +
    "viene ningún bus o no hay ubicación en vivo.")]
public sealed record PublicArrivalDirectionResponse(
    Direction Direction,
    string? ToName,
    [property: Description("Distancia del pasajero a la ruta, en metros.")] int DistanceToRouteM,
    int? BusesInService,
    NextBusResponse? NextBus);

public sealed class PublicArrivalsQueryValidator : AbstractValidator<PublicArrivalsQuery>
{
    public PublicArrivalsQueryValidator(IOptions<ServiceAreaOptions> serviceArea)
    {
        ArgumentNullException.ThrowIfNull(serviceArea);
        RuleFor(q => q.Lat).NotNull().WithMessage("Envíe la ubicación del pasajero (lat y lng).");
        RuleFor(q => q.Lng).NotNull().WithMessage("Envíe la ubicación del pasajero (lat y lng).");
        RuleFor(q => q)
            .Must(q => q.Lat is not { } lat || q.Lng is not { } lng || serviceArea.Value.Contains(lng, lat))
            .OverridePropertyName("lat")
            .WithMessage("La ubicación está fuera del área de servicio.");
        RuleFor(q => q.RadiusM)
            .InclusiveBetween(1, PublicLineService.MaxRadiusM)
            .WithMessage($"El radio debe estar entre 1 y {PublicLineService.MaxRadiusM} metros.");
    }
}

public sealed class PublicArrivalsService(
    PublicLineService lines,
    ArrivalEstimator estimator,
    IValidator<PublicArrivalsQuery> validator,
    TimeProvider timeProvider)
{
    public const int MaxLines = 10;

    public async Task<PublicArrivalsResponse> GetAsync(PublicArrivalsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var lat = query.Lat!.Value;
        var lng = query.Lng!.Value;
        var nearby = await lines.NearbyAsync(lat, lng, query.RadiusM ?? PublicLineService.DefaultRadiusM, MaxLines, term: null, cancellationToken);
        var keys = nearby.SelectMany(line => line.Directions.Select(direction => new LiveLineKey(line.Id, direction.Direction))).ToList();
        var estimates = await estimator.EstimateAsync(keys, lat, lng, cancellationToken);
        return new PublicArrivalsResponse(
            timeProvider.GetUtcNow(),
            estimates is not null,
            [.. nearby.Select(line => new PublicArrivalLineResponse(
                line.Id,
                line.Code,
                line.Name,
                line.Color,
                line.CentralName,
                [.. line.Directions.Select(direction =>
                {
                    var estimate = estimates?.GetValueOrDefault(new LiveLineKey(line.Id, direction.Direction));
                    return new PublicArrivalDirectionResponse(
                        direction.Direction,
                        direction.ToName,
                        direction.DistanceM!.Value,
                        estimate?.BusesInService ?? (estimates is null ? null : 0),
                        estimate?.NextBus);
                })]))]);
    }
}
