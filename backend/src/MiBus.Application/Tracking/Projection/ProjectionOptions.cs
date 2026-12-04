namespace MiBus.Application.Tracking.Projection;

public sealed class ProjectionOptions
{
    public const string Section = "Tracking:Projection";

    public double BackwardToleranceM { get; set; } = 100;

    public double MinForwardWindowM { get; set; } = 500;

    public double MaxSpeedKmh { get; set; } = 80;

    public TimeSpan MaxElapsed { get; set; } = TimeSpan.FromSeconds(600);

    public double TripStartWindowM { get; set; } = 1000;

    public TimeSpan TripStartGrace { get; set; } = TimeSpan.FromMinutes(5);

    public double JumpOffRouteM { get; set; } = 150;

    public double JumpImprovementM { get; set; } = 50;

    public double OffRouteM { get; set; } = 300;

    public int MaxCachedRoutes { get; set; } = 500;

    public bool IsValid =>
        BackwardToleranceM >= 0
        && MinForwardWindowM > 0
        && MaxSpeedKmh > 0
        && MaxElapsed > TimeSpan.Zero
        && TripStartWindowM > 0
        && TripStartGrace >= TimeSpan.Zero
        && JumpOffRouteM > 0
        && JumpImprovementM >= 0
        && OffRouteM > 0
        && MaxCachedRoutes > 0;
}
