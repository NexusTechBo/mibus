using MiBus.Domain;

namespace MiBus.Application.Tracking.Contracts;

/// <summary>
/// Evento del servidor a los clientes con la última posición conocida de un bus.
/// Solo lleva datos públicos (sin tenant, chofer ni sesión).
/// </summary>
/// <param name="BusId">Bus que se movió.</param>
/// <param name="LineId">Línea a la que pertenece el bus.</param>
/// <param name="Direction">Sentido en que circula.</param>
/// <param name="Lat">Latitud en grados (SRID 4326).</param>
/// <param name="Lng">Longitud en grados (SRID 4326).</param>
/// <param name="SpeedKmh">Velocidad en km/h; <see langword="null"/> si el chofer no la reportó.</param>
/// <param name="Heading">Rumbo en grados (0 a menos de 360); <see langword="null"/> si el chofer no lo reportó.</param>
/// <param name="RecordedAt">Instante UTC en que el GPS tomó la posición.</param>
public sealed record BusMoved(
    Guid BusId,
    Guid LineId,
    Direction Direction,
    double Lat,
    double Lng,
    double? SpeedKmh,
    double? Heading,
    DateTimeOffset RecordedAt);
