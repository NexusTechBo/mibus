using MiBus.Domain.Common;

namespace MiBus.Domain.Alerts;

public sealed record AlertThresholds(
    bool OffRouteEnabled,
    int OffRouteM,
    int OffRouteMinutes,
    bool StoppedEnabled,
    int StoppedMinutes,
    int TerminalRadiusM,
    bool NoSignalEnabled,
    int NoSignalMinutes)
{
    public const int MinOffRouteM = 100;
    public const int MaxOffRouteM = 2000;
    public const int MinOffRouteMinutes = 1;
    public const int MaxOffRouteMinutes = 30;
    public const int MinStoppedMinutes = 3;
    public const int MaxStoppedMinutes = 60;
    public const int MinTerminalRadiusM = 100;
    public const int MaxTerminalRadiusM = 1000;
    public const int MinNoSignalMinutes = 1;
    public const int MaxNoSignalMinutes = 30;

    public static AlertThresholds Default { get; } = new(
        OffRouteEnabled: true,
        OffRouteM: 300,
        OffRouteMinutes: 3,
        StoppedEnabled: true,
        StoppedMinutes: 10,
        TerminalRadiusM: 300,
        NoSignalEnabled: true,
        NoSignalMinutes: 2);

    public TimeSpan OffRouteDuration => TimeSpan.FromMinutes(OffRouteMinutes);

    public TimeSpan StoppedDuration => TimeSpan.FromMinutes(StoppedMinutes);

    public TimeSpan NoSignalDuration => TimeSpan.FromMinutes(NoSignalMinutes);

    public TimeSpan LongestDuration => new[] { OffRouteDuration, StoppedDuration, NoSignalDuration }.Max();

    public AlertThresholds EnsureValid()
    {
        Ensure(OffRouteM, MinOffRouteM, MaxOffRouteM, "La distancia fuera de ruta", "m");
        Ensure(OffRouteMinutes, MinOffRouteMinutes, MaxOffRouteMinutes, "El tiempo fuera de ruta", "min");
        Ensure(StoppedMinutes, MinStoppedMinutes, MaxStoppedMinutes, "El tiempo detenido", "min");
        Ensure(TerminalRadiusM, MinTerminalRadiusM, MaxTerminalRadiusM, "El radio de los extremos", "m");
        Ensure(NoSignalMinutes, MinNoSignalMinutes, MaxNoSignalMinutes, "El tiempo sin señal", "min");
        return this;
    }

    private static void Ensure(int value, int min, int max, string label, string unit)
    {
        if (value < min || value > max)
        {
            throw new DomainException($"{label} debe estar entre {min} y {max} {unit}.");
        }
    }
}
