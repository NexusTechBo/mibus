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
}
