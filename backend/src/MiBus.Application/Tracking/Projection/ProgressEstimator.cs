namespace MiBus.Application.Tracking.Projection;

public readonly record struct PreviousProgress(double ProgressM, DateTimeOffset RecordedAt);

public enum ProjectionStart
{
    Previous,

    TripStart,

    Global,
}

public readonly record struct ProgressEstimate(double ProgressM, double OffRouteM, bool Jumped);

public static class ProgressEstimator
{
    public static ProgressEstimate Estimate(
        ProjectedRoute route,
        double lat,
        double lng,
        DateTimeOffset recordedAt,
        ProjectionStart start,
        PreviousProgress? previous,
        ProjectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(options);

        RouteProjection? global = null;
        RouteProjection Global() => global ??= route.Project(lat, lng);

        ProjectionWindow? window = (start, previous) switch
        {
            (ProjectionStart.Previous, { } prev) => ForwardWindow(prev, recordedAt, options),
            (ProjectionStart.TripStart, _) => new ProjectionWindow(0, options.TripStartWindowM),
            _ => null,
        };

        var chosen = window is { } range ? route.Project(lat, lng, range) : Global();
        var jumped = false;
        if (window is not null && chosen.OffRouteM > options.JumpOffRouteM && Global().OffRouteM <= chosen.OffRouteM - options.JumpImprovementM)
        {
            chosen = Global();
            jumped = true;
        }

        var progress = chosen.OffRouteM > options.OffRouteM
            ? previous is { } held && start == ProjectionStart.Previous ? held.ProgressM : Global().ProgressM
            : chosen.ProgressM;
        return new ProgressEstimate(progress, chosen.OffRouteM, jumped);
    }

    private static ProjectionWindow ForwardWindow(PreviousProgress previous, DateTimeOffset recordedAt, ProjectionOptions options)
    {
        var elapsed = recordedAt - previous.RecordedAt;
        var seconds = Math.Clamp(elapsed.TotalSeconds, 0, options.MaxElapsed.TotalSeconds);
        var forward = Math.Max(options.MinForwardWindowM, 2 * options.MaxSpeedKmh / 3.6 * seconds);
        return new ProjectionWindow(previous.ProgressM - options.BackwardToleranceM, previous.ProgressM + forward);
    }
}
