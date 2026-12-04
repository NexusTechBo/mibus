namespace MiBus.Application.Tracking.Live;

public sealed class LiveBusOptions
{
    public const string Section = "Tracking:Live";

    public TimeSpan BusTtl { get; set; } = TimeSpan.FromMinutes(10);

    public TimeSpan OccupancyStaleAfter { get; set; } = TimeSpan.FromMinutes(20);

    public bool IsValid => BusTtl >= TimeSpan.FromSeconds(30) && OccupancyStaleAfter > TimeSpan.Zero;
}
