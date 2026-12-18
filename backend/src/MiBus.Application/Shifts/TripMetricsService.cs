using MiBus.Application.Persistence;
using MiBus.Application.Tracking.History;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed class TripMetricsOptions
{
    public const string Section = "Worker:TripDistance";

    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan MinSettleDelay = ShiftAssignment.ClosedGrace + TimeSpan.FromMinutes(5);

    public TimeSpan SettleDelay { get; set; } = MinSettleDelay;

    public int BatchSize { get; set; } = 200;

    public double SimplifyToleranceM { get; set; } = 10;

    public TimeSpan MaxAge { get; set; } = TimeSpan.FromDays(90);

    public double CompletionRatio { get; set; } = TripCompletion.DefaultRatio;

    public bool IsValid =>
        Interval > TimeSpan.Zero
        && SettleDelay >= MinSettleDelay
        && BatchSize is >= 1 and <= 5000
        && SimplifyToleranceM >= 0
        && MaxAge > SettleDelay
        && CompletionRatio is >= TripCompletion.MinRatio and <= TripCompletion.MaxRatio;
}

public sealed record TripMetricsSummary(int Measured, bool Skipped);

public sealed class TripMetricsService(
    IAppDbContext db,
    IPositionHistory history,
    ILiveSignals signals,
    TripMetricsOptions options,
    TimeProvider timeProvider)
{
    public static readonly TimeSpan PositionTolerance = TimeSpan.FromMinutes(1);

    public async Task<TripMetricsSummary> RunAsync(CancellationToken cancellationToken)
    {
        var behind = await signals.IsHistoryBehindAsync(cancellationToken);
        if (!behind.IsAvailable || behind.Value)
        {
            return new TripMetricsSummary(0, Skipped: true);
        }

        var now = timeProvider.GetUtcNow();
        var settledBefore = now - options.SettleDelay;
        var notBefore = now - options.MaxAge;
        var trips = await (
                from trip in db.Trips.AsNoTracking()
                where trip.MeasuredAt == null && trip.EndedAt != null && trip.EndedAt < settledBefore && trip.EndedAt > notBefore
                join route in db.Routes on trip.RouteId equals route.Id
                orderby trip.EndedAt descending, trip.Id
                select new PendingTrip(trip.Id, trip.StartedAt, trip.EndedAt!.Value, trip.DistanceM, route.LengthM))
            .Take(options.BatchSize)
            .ToListAsync(cancellationToken);

        var measured = 0;
        foreach (var trip in trips)
        {
            var recorded = await history.MeasureTripAsync(
                new TripMeasurementQuery(
                    trip.Id,
                    trip.StartedAt - PositionTolerance,
                    trip.EndedAt + PositionTolerance,
                    options.SimplifyToleranceM,
                    TripCompletion.OnRouteMaxOffRouteM,
                    TripCompletion.MidpointM(trip.RouteLengthM)),
                cancellationToken);
            measured += recorded.Positions == 0 && trip.PreviousDistanceM is { } previous
                ? await KeepPreviousDistanceAsync(trip.Id, previous, now, cancellationToken)
                : await StoreAsync(trip, recorded, now, cancellationToken);
        }

        return new TripMetricsSummary(measured, Skipped: false);
    }

    private Task<int> StoreAsync(PendingTrip trip, RecordedTripMetrics recorded, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var metrics = TripCompletion.Evaluate(
            new TripMeasurement(
                (int)Math.Round(Math.Max(0, recorded.LengthM), MidpointRounding.AwayFromZero),
                Math.Max(0, recorded.CoveredM),
                recorded.MidCrossedAt),
            trip.RouteLengthM,
            options.CompletionRatio);
        int? distance = metrics.DistanceM;
        int? covered = metrics.CoveredM;
        bool? completed = metrics.Completed;
        var midCrossedAt = metrics.MidCrossedAt;
        DateTimeOffset? measuredAt = now;
        return db.Trips
            .Where(t => t.Id == trip.Id && t.MeasuredAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.DistanceM, distance)
                    .SetProperty(t => t.CoveredM, covered)
                    .SetProperty(t => t.Completed, completed)
                    .SetProperty(t => t.MidCrossedAt, midCrossedAt)
                    .SetProperty(t => t.MeasuredAt, measuredAt)
                    .SetProperty(t => t.UpdatedAt, now),
                cancellationToken);
    }

    private Task<int> KeepPreviousDistanceAsync(Guid tripId, int previousDistanceM, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset? measuredAt = now;
        return db.Trips
            .Where(t => t.Id == tripId && t.MeasuredAt == null && t.DistanceM == previousDistanceM)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(t => t.MeasuredAt, measuredAt)
                    .SetProperty(t => t.UpdatedAt, now),
                cancellationToken);
    }

    private sealed record PendingTrip(Guid Id, DateTimeOffset StartedAt, DateTimeOffset EndedAt, int? PreviousDistanceM, int RouteLengthM);
}
