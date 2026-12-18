namespace MiBus.Application.Alerts;

public sealed class AlertDetectionOptions
{
    public const string Section = "Worker:Alerts";

    public static readonly TimeSpan WindowMargin = TimeSpan.FromMinutes(2);

    public static readonly TimeSpan FutureSkew = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan MinResolveAfter = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan MaxResolveAfter = TimeSpan.FromMinutes(30);

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan ResolveAfter { get; set; } = TimeSpan.FromMinutes(1);

    public bool IsValid =>
        Interval > TimeSpan.Zero
        && ResolveAfter >= MinResolveAfter
        && ResolveAfter <= MaxResolveAfter;
}
