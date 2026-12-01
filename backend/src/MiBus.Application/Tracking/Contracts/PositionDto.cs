namespace MiBus.Application.Tracking.Contracts;

/// <summary>Una posición GPS reportada por el celular del chofer.</summary>
/// <remarks>
/// En JSON el orden de las propiedades no importa. <c>speedKmh</c> y <c>heading</c> van al final del
/// constructor con valor por defecto para que el OpenAPI los publique como opcionales.
/// </remarks>
/// <param name="Seq">Número de secuencia dentro de la sesión del chofer; crece con cada posición.</param>
/// <param name="Lat">Latitud en grados (WGS 84, SRID 4326).</param>
/// <param name="Lng">Longitud en grados (WGS 84, SRID 4326).</param>
/// <param name="AccuracyM">Precisión horizontal del GPS en metros.</param>
/// <param name="RecordedAt">Instante UTC en que el GPS tomó la posición.</param>
/// <param name="SpeedKmh">Velocidad en km/h (0–200). Opcional: <see langword="null"/> si el GPS no la entrega.</param>
/// <param name="Heading">Rumbo en grados (0 a menos de 360, 0 = norte). Opcional: <see langword="null"/> si el GPS no lo entrega (por ejemplo, con el celular quieto).</param>
public sealed record PositionDto(
    long Seq,
    double Lat,
    double Lng,
    double AccuracyM,
    DateTimeOffset RecordedAt,
    double? SpeedKmh = null,
    double? Heading = null);
