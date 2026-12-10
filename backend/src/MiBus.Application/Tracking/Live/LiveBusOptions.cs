namespace MiBus.Application.Tracking.Live;

public sealed class LiveBusOptions
{
    public const string Section = "Tracking:Live";

    public TimeSpan BusTtl { get; set; } = TimeSpan.FromMinutes(10);

    public TimeSpan OccupancyStaleAfter { get; set; } = TimeSpan.FromMinutes(20);

    public static readonly TimeSpan MaxLineReadCacheTtl = TimeSpan.FromSeconds(5);

    public TimeSpan LineReadCacheTtl { get; set; } = TimeSpan.FromSeconds(1);

    public bool IsValid =>
        BusTtl >= TimeSpan.FromSeconds(30)
        && OccupancyStaleAfter > TimeSpan.Zero
        && LineReadCacheTtl >= TimeSpan.Zero
        && LineReadCacheTtl <= MaxLineReadCacheTtl;
}
