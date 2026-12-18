using MiBus.Domain.Common;

namespace MiBus.Domain.Alerts;

public sealed class AlertSettings : Entity, ITenantOwned
{
    private AlertSettings()
    {
    }

    public Guid TenantId { get; private set; }

    public bool OffRouteEnabled { get; private set; }

    public int OffRouteM { get; private set; }

    public int OffRouteMinutes { get; private set; }

    public bool StoppedEnabled { get; private set; }

    public int StoppedMinutes { get; private set; }

    public int TerminalRadiusM { get; private set; }

    public bool NoSignalEnabled { get; private set; }

    public int NoSignalMinutes { get; private set; }

    public AlertThresholds Thresholds => new(
        OffRouteEnabled,
        OffRouteM,
        OffRouteMinutes,
        StoppedEnabled,
        StoppedMinutes,
        TerminalRadiusM,
        NoSignalEnabled,
        NoSignalMinutes);

    public static AlertSettings Create(AlertThresholds thresholds)
    {
        var settings = new AlertSettings();
        settings.Apply(thresholds);
        return settings;
    }

    public bool Update(AlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (thresholds == Thresholds)
        {
            return false;
        }

        Apply(thresholds);
        return true;
    }

    private void Apply(AlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        thresholds.EnsureValid();
        OffRouteEnabled = thresholds.OffRouteEnabled;
        OffRouteM = thresholds.OffRouteM;
        OffRouteMinutes = thresholds.OffRouteMinutes;
        StoppedEnabled = thresholds.StoppedEnabled;
        StoppedMinutes = thresholds.StoppedMinutes;
        TerminalRadiusM = thresholds.TerminalRadiusM;
        NoSignalEnabled = thresholds.NoSignalEnabled;
        NoSignalMinutes = thresholds.NoSignalMinutes;
    }
}
