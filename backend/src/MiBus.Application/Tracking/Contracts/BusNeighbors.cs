using System.ComponentModel;

namespace MiBus.Application.Tracking.Contracts;

[Description(
    "Buses vecinos en la misma ruta y sentido: ahead es el que va adelante y behind el que viene atrás (null si no hay o no " +
    "reportó en los últimos 2 min). gapMinutes es una estimación con la velocidad promedio reciente, entre 10 y 60 km/h.")]
public sealed record BusNeighbors(BusNeighbor? Ahead, BusNeighbor? Behind, DateTimeOffset ComputedAt);

public sealed record BusNeighbor(
    Guid BusId,
    string InternalNumber,
    [property: Description("Distancia por la ruta, en metros.")] int GapM,
    [property: Description("Minutos estimados entre los dos buses, redondeados hacia arriba.")] int GapMinutes);
