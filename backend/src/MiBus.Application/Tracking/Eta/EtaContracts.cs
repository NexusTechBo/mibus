using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Options;

namespace MiBus.Application.Tracking.Eta;

public sealed record LineEtaQuery(Direction? Dir = null, double? Lat = null, double? Lng = null);

[Description(
    "Tiempo estimado de llegada de los buses que vienen hacia el pasajero. routeId, routeLengthM y passengerProgressM son de la " +
    "ruta con más buses en servicio (null si no hay buses); passengerProgressM es la proyección del pasajero sobre esa ruta, " +
    "distanceToRouteM su distancia a ella y farFromRoute es true si pasa de 500 m (el ETA se calcula igual). buses: como máximo " +
    "5, ordenados por etaSeconds.")]
public sealed record LineEtaResponse(
    Guid LineId,
    Direction Direction,
    Guid? RouteId,
    int? RouteLengthM,
    int? PassengerProgressM,
    int? DistanceToRouteM,
    bool FarFromRoute,
    DateTimeOffset ComputedAt,
    IReadOnlyList<BusEtaResponse> Buses);

public sealed record BusEtaResponse(
    Guid BusId,
    string InternalNumber,
    string Plate,
    Guid RouteId,
    [property: Description("Avance del bus sobre su ruta, en metros.")] int ProgressM,
    [property: Description("Distancia por la ruta hasta el pasajero, en metros.")] int DistanceM,
    int EtaSeconds,
    [property: Description("Velocidad usada para el cálculo: la promedio reciente o la del GPS, entre 10 y 60 km/h.")] double SpeedKmhUsed,
    OccupancyLevel? Occupancy,
    DateTimeOffset RecordedAt);

[Description(
    "El próximo bus que viene hacia el pasajero en ese sentido: el de menor etaSeconds entre los que reportaron en los últimos " +
    "2 min, están a 300 m o menos de la ruta y todavía no pasaron por el punto del pasajero. lat y lng con 5 decimales.")]
public sealed record NextBusResponse(
    Guid BusId,
    string InternalNumber,
    int EtaSeconds,
    [property: Description("Distancia por la ruta hasta el pasajero, en metros.")] int DistanceM,
    OccupancyLevel? Occupancy,
    double Lat,
    double Lng,
    DateTimeOffset RecordedAt);

public sealed class LineEtaQueryValidator : AbstractValidator<LineEtaQuery>
{
    public LineEtaQueryValidator(IOptions<ServiceAreaOptions> serviceArea)
    {
        ArgumentNullException.ThrowIfNull(serviceArea);
        RuleFor(q => q.Dir)
            .NotNull().WithMessage("Envíe el sentido (dir): Outbound (ida) o Inbound (vuelta).")
            .IsInEnum().WithMessage("El sentido no es válido. Use Outbound (ida) o Inbound (vuelta).");
        RuleFor(q => q.Lat).NotNull().WithMessage("Envíe la ubicación del pasajero (lat y lng).");
        RuleFor(q => q.Lng).NotNull().WithMessage("Envíe la ubicación del pasajero (lat y lng).");
        RuleFor(q => q)
            .Must(q => q.Lat is not { } lat || q.Lng is not { } lng || serviceArea.Value.Contains(lng, lat))
            .OverridePropertyName("lat")
            .WithMessage("La ubicación está fuera del área de servicio.");
    }
}
