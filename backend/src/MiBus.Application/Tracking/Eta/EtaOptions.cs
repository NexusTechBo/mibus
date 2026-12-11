using MiBus.Application.Tracking.Live;

namespace MiBus.Application.Tracking.Eta;

public sealed class EtaOptions
{
    public const string Section = "Tracking:Eta";

    public double MinSpeedKmh { get; set; } = 10;

    public double MaxSpeedKmh { get; set; } = 60;

    public TimeSpan MaxReportAge { get; set; } = TimeSpan.FromMinutes(2);

    public double MaxOffRouteM { get; set; } = 300;

    public double FarFromRouteM { get; set; } = 500;

    public int MaxBuses { get; set; } = 5;

    public bool IsValid =>
        MinSpeedKmh > 0
        && MaxSpeedKmh >= MinSpeedKmh
        && MaxReportAge > TimeSpan.Zero
        && MaxOffRouteM > 0
        && FarFromRouteM > 0
        && MaxBuses is >= 1 and <= 50;

    public double SpeedKmhFor(LiveBusState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Math.Clamp(state.AvgSpeedKmh ?? state.SpeedKmh ?? MinSpeedKmh, MinSpeedKmh, MaxSpeedKmh);
    }

    public bool IsUsable(LiveBusState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.ProgressM is not null
            && now - state.RecordedAt <= MaxReportAge
            && !LiveBusMessages.IsOffRoute(state, MaxOffRouteM);
    }

    public static int Minutes(double distanceM, double speedKmh) => CeilingOf(TravelSeconds(distanceM, speedKmh) / 60);

    public static int Seconds(double distanceM, double speedKmh) => CeilingOf(TravelSeconds(distanceM, speedKmh));

    private static double TravelSeconds(double distanceM, double speedKmh) => Math.Max(0, distanceM) / (speedKmh / 3.6);

    private static int CeilingOf(double value) => (int)Math.Ceiling(Math.Round(value, 6));
}
