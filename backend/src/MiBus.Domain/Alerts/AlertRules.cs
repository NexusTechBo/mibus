namespace MiBus.Domain.Alerts;

public static class AlertRules
{
    public const int StoppedToleranceM = 50;
    public const int StoppedResumeM = 100;
    public const double SlowSpeedKmh = 3;

    public static bool MaybeOffRoute(double? offRouteM, AlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return thresholds.OffRouteEnabled && offRouteM > thresholds.OffRouteM;
    }

    public static bool MaybeStopped(double? avgSpeedKmh, double? speedKmh, double? progressM, double? offRouteM, int? routeLengthM, AlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return thresholds.StoppedEnabled
            && (avgSpeedKmh ?? speedKmh) < SlowSpeedKmh
            && offRouteM <= thresholds.OffRouteM
            && progressM is { } progress
            && routeLengthM is { } length
            && IsMidRoute((int)Math.Round(progress), length, thresholds.TerminalRadiusM);
    }

    public static bool IsMidRoute(int progressM, int routeLengthM, int terminalRadiusM) =>
        progressM >= terminalRadiusM && progressM <= routeLengthM - terminalRadiusM;

    public static DateTimeOffset? OffRouteSince(TripConditions? conditions, AlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return thresholds.OffRouteEnabled
            && conditions is { LastOffRouteM: { } last, OutsideSince: { } since }
            && last > thresholds.OffRouteM
            && conditions.LastAt - since >= thresholds.OffRouteDuration
                ? since
                : null;
    }

    public static bool OffRouteResolved(TripConditions? conditions, AlertThresholds thresholds, TimeSpan resolveAfter)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return conditions is { LastOffRouteM: { } last, InsideSince: { } since }
            && last <= thresholds.OffRouteM
            && conditions.LastAt - since >= resolveAfter;
    }

    public static DateTimeOffset? StoppedSince(TripConditions? conditions, AlertThresholds thresholds, int? routeLengthM)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return thresholds.StoppedEnabled
            && conditions is { StoppedSince: { } since, LastProgressM: { } progress, LastOffRouteM: { } offRoute }
            && routeLengthM is { } length
            && offRoute <= thresholds.OffRouteM
            && IsMidRoute(progress, length, thresholds.TerminalRadiusM)
            && conditions.LastAt - since >= thresholds.StoppedDuration
                ? since
                : null;
    }

    public static bool StoppedResolved(
        Guid? alertTripId,
        int? stoppedProgressM,
        Guid? currentTripId,
        TripConditions? conditions,
        AlertThresholds thresholds,
        int? routeLengthM)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (currentTripId is null || alertTripId != currentTripId)
        {
            return true;
        }

        if (conditions is not { LastProgressM: { } progress })
        {
            return false;
        }

        if (stoppedProgressM is { } stopped && Math.Abs(progress - stopped) > StoppedResumeM)
        {
            return true;
        }

        return routeLengthM is { } length && !IsMidRoute(progress, length, thresholds.TerminalRadiusM);
    }

    public static DateTimeOffset? NoSignalSince(
        DateTimeOffset shiftStartedAt,
        DateTimeOffset? lastSignalAt,
        AlertThresholds thresholds,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (!thresholds.NoSignalEnabled)
        {
            return null;
        }

        var last = lastSignalAt is { } signal && signal > shiftStartedAt ? signal : shiftStartedAt;
        return now - last > thresholds.NoSignalDuration ? last : null;
    }

    public static bool NoSignalResolved(DateTimeOffset alertStartedAt, DateTimeOffset? lastSignalAt) =>
        lastSignalAt is { } signal && signal > alertStartedAt;
}
