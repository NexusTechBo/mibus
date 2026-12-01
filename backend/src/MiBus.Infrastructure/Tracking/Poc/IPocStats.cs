using MiBus.Application.Tracking;
using MiBus.Domain;

namespace MiBus.Infrastructure.Tracking.Poc;

/// <summary>Estadísticas de campo de la PoC del Hito 1 (solo Development).</summary>
public interface IPocStats
{
    /// <summary>Calcula las estadísticas actuales por dispositivo y transporte.</summary>
    PocStatsSnapshot GetSnapshot();

    /// <summary>Copia del registro de posiciones recibidas (acotado; las más viejas se descartan).</summary>
    IReadOnlyList<PocPositionLogEntry> GetPositionLog();
}

/// <summary>Estadísticas de la PoC en un instante.</summary>
/// <param name="GeneratedAt">Instante UTC del cálculo.</param>
/// <param name="GapThresholdSeconds">Umbral de hueco entre posiciones aceptadas consecutivas.</param>
/// <param name="Devices">Una entrada por bus y transporte.</param>
public sealed record PocStatsSnapshot(
    DateTimeOffset GeneratedAt,
    double GapThresholdSeconds,
    IReadOnlyList<PocDeviceStats> Devices);

/// <summary>Estadísticas de un dispositivo (bus) en un transporte.</summary>
/// <param name="BusId">Bus del dispositivo.</param>
/// <param name="LineId">Línea del bus.</param>
/// <param name="Direction">Sentido del bus.</param>
/// <param name="Transport">Transporte por el que llegaron las posiciones.</param>
/// <param name="Batches">Lotes válidos recibidos.</param>
/// <param name="Received">Posiciones recibidas (aceptadas + duplicadas + rechazadas).</param>
/// <param name="Accepted">Posiciones aceptadas.</param>
/// <param name="Duplicates">Posiciones duplicadas.</param>
/// <param name="Rejected">Posiciones rechazadas (total).</param>
/// <param name="RejectedFutureTimestamp">Rechazadas por fecha futura.</param>
/// <param name="RejectedInvalidCoordinates">Rechazadas por coordenadas fuera de rango.</param>
/// <param name="RejectedLowAccuracy">Rechazadas por precisión.</param>
/// <param name="Broadcast">Posiciones difundidas como <c>BusMoved</c>.</param>
/// <param name="SanitizedFields">Campos <c>speedKmh</c>/<c>heading</c> descartados por estar fuera de rango.</param>
/// <param name="Gaps">Huecos mayores al umbral entre <c>recordedAt</c> consecutivos aceptados.</param>
/// <param name="MaxGapSeconds">Mayor hueco entre <c>recordedAt</c> consecutivos aceptados.</param>
/// <param name="Latency">Latencia <c>receivedAt - recordedAt</c> de las aceptadas.</param>
/// <param name="FirstRecordedAt">Primer <c>recordedAt</c> aceptado.</param>
/// <param name="LastRecordedAt">Último <c>recordedAt</c> aceptado.</param>
/// <param name="LastReceivedAt">Último lote recibido.</param>
public sealed record PocDeviceStats(
    Guid BusId,
    Guid LineId,
    Direction Direction,
    PositionTransport Transport,
    long Batches,
    long Received,
    long Accepted,
    long Duplicates,
    long Rejected,
    long RejectedFutureTimestamp,
    long RejectedInvalidCoordinates,
    long RejectedLowAccuracy,
    long Broadcast,
    long SanitizedFields,
    int Gaps,
    double MaxGapSeconds,
    PocLatencyStats Latency,
    DateTimeOffset? FirstRecordedAt,
    DateTimeOffset? LastRecordedAt,
    DateTimeOffset? LastReceivedAt);

/// <summary>Percentiles de latencia en milisegundos (rango más cercano sobre las muestras retenidas).</summary>
/// <param name="Samples">Muestras usadas.</param>
/// <param name="P50Ms">Mediana.</param>
/// <param name="P95Ms">Percentil 95.</param>
/// <param name="MaxMs">Máximo.</param>
public sealed record PocLatencyStats(int Samples, double P50Ms, double P95Ms, double MaxMs);

/// <summary>Una fila del CSV de posiciones de la PoC.</summary>
/// <param name="ReceivedAt">Instante UTC en que llegó el lote.</param>
/// <param name="BusId">Bus emisor.</param>
/// <param name="Transport">Transporte.</param>
/// <param name="SessionId">Sesión del chofer.</param>
/// <param name="Seq">Secuencia.</param>
/// <param name="RecordedAt">Instante UTC del GPS.</param>
/// <param name="Lat">Latitud.</param>
/// <param name="Lng">Longitud.</param>
/// <param name="AccuracyM">Precisión en metros.</param>
/// <param name="SpeedKmh">Velocidad en km/h conservada (vacía si no vino o se descartó).</param>
/// <param name="Heading">Rumbo en grados conservado (vacío si no vino o se descartó).</param>
/// <param name="Outcome">Resultado de la recepción.</param>
/// <param name="Broadcast">Si se difundió.</param>
/// <param name="SanitizedFields">Campos opcionales descartados por estar fuera de rango.</param>
public sealed record PocPositionLogEntry(
    DateTimeOffset ReceivedAt,
    Guid BusId,
    PositionTransport Transport,
    Guid SessionId,
    long Seq,
    DateTimeOffset RecordedAt,
    double Lat,
    double Lng,
    double AccuracyM,
    double? SpeedKmh,
    double? Heading,
    PositionOutcome Outcome,
    bool Broadcast,
    int SanitizedFields);
