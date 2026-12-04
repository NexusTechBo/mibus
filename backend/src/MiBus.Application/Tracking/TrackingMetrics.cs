using System.Diagnostics.Metrics;

namespace MiBus.Application.Tracking;

public static class TrackingMetrics
{
    public const string MeterName = "MiBus.Tracking";

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> LiveUnavailable =
        Meter.CreateCounter<long>("mibus.tracking.live_unavailable", description: "Operaciones del estado vivo omitidas porque Redis no respondió.");

    public static readonly Counter<long> ProjectionJumps =
        Meter.CreateCounter<long>("mibus.tracking.projection_jumps", description: "Posiciones proyectadas con la búsqueda global por un salto.");

    public static readonly Counter<long> PositionsWritten =
        Meter.CreateCounter<long>("mibus.positions.written", description: "Posiciones guardadas en el historial.");

    public static readonly Counter<long> PositionsDropped =
        Meter.CreateCounter<long>("mibus.positions.dropped", description: "Posiciones descartadas porque el canal del historial estaba lleno.");

    public static readonly Counter<long> PositionsRejected =
        Meter.CreateCounter<long>("mibus.positions.rejected", description: "Posiciones que la base rechazó al guardar el historial.");

    public static readonly Histogram<double> PositionsFlushDuration =
        Meter.CreateHistogram<double>("mibus.positions.flush.duration", unit: "ms", description: "Duración de cada vaciado del historial.");

    public static readonly UpDownCounter<long> PositionsChannelDepth =
        Meter.CreateUpDownCounter<long>("mibus.positions.channel.depth", description: "Posiciones en espera de guardarse en el historial.");
}
