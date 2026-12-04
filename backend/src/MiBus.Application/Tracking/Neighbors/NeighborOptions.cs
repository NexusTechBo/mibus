namespace MiBus.Application.Tracking.Neighbors;

public sealed class NeighborOptions
{
    public const string Section = "Tracking:Neighbors";

    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromSeconds(10);

    public int MaxCachedBuses { get; set; } = 20_000;

    public bool IsValid => RefreshInterval >= TimeSpan.Zero && MaxCachedBuses > 0;
}
