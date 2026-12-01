namespace MiBus.Application.Tracking;

public sealed class PositionIngestionOptions
{
    public TimeSpan MaxFutureSkew { get; init; } = TimeSpan.FromMinutes(1);

    public double MaxAccuracyMeters { get; init; } = 50;

    public double MaxSpeedKmh { get; init; } = 200;

    public int MaxTrackedSessions { get; init; } = 50_000;
}
