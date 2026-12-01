namespace MiBus.Application.Tracking;

/// <summary>Resultado del procesamiento de una posición individual dentro de un lote.</summary>
public enum PositionOutcome
{
    /// <summary>Aceptada (puede no difundirse si es más vieja que la última conocida del bus).</summary>
    Accepted,

    /// <summary>Descartada porque su <c>(sessionId, seq)</c> ya se había recibido.</summary>
    Duplicate,

    /// <summary>Rechazada: <c>recordedAt</c> más de 1 minuto en el futuro.</summary>
    RejectedFutureTimestamp,

    /// <summary>Rechazada: latitud o longitud fuera de rango.</summary>
    RejectedInvalidCoordinates,

    /// <summary>Rechazada: precisión peor que el máximo permitido (50 m).</summary>
    RejectedLowAccuracy,
}
