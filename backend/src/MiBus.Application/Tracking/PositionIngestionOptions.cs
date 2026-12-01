namespace MiBus.Application.Tracking;

/// <summary>Parámetros de la recepción de posiciones. Los valores por defecto son las reglas aprobadas.</summary>
public sealed class PositionIngestionOptions
{
    /// <summary>Tolerancia hacia el futuro de <c>recordedAt</c> respecto del reloj del servidor.</summary>
    public TimeSpan MaxFutureSkew { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Precisión máxima aceptada, en metros.</summary>
    public double MaxAccuracyMeters { get; init; } = 50;

    /// <summary>
    /// Velocidad máxima válida en km/h. Una <c>speedKmh</c> fuera de 0..este valor se descarta (queda
    /// <see langword="null"/>) sin rechazar la posición.
    /// </summary>
    public double MaxSpeedKmh { get; init; } = 200;

    /// <summary>
    /// Máximo de sesiones <c>(bus, sessionId)</c> recordadas para descartar duplicados. Al superarlo se
    /// olvidan las de menor actividad reciente. Cada sesión ocupa ~200 bytes.
    /// </summary>
    public int MaxTrackedSessions { get; init; } = 50_000;
}
