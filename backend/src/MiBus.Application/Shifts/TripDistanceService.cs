using MiBus.Application.Persistence;
using MiBus.Application.Tracking.History;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed class TripDistanceOptions
{
    public const string Section = "Worker:TripDistance";

    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan MinSettleDelay = ShiftAssignment.ClosedGrace + TimeSpan.FromMinutes(5);

    public TimeSpan SettleDelay { get; set; } = MinSettleDelay;

    public int BatchSize { get; set; } = 200;

    public double SimplifyToleranceM { get; set; } = 10;

    public TimeSpan MaxAge { get; set; } = TimeSpan.FromDays(90);

    public bool IsValid =>
        Interval > TimeSpan.Zero
        && SettleDelay >= MinSettleDelay
        && BatchSize is >= 1 and <= 5000
        && SimplifyToleranceM >= 0
        && MaxAge > SettleDelay;
}

public sealed record TripDistanceSummary(int Measured, bool Skipped);

public sealed class TripDistanceService(
    IAppDbContext db,
    IPositionHistory history,
    ILiveSignals signals,
    TripDistanceOptions options,
    TimeProvider timeProvider)
{
    public static readonly TimeSpan PositionTolerance = TimeSpan.FromMinutes(1);

    public async Task<TripDistanceSummary> RunAsync(CancellationToken cancellationToken)
    {
        var behind = await signals.IsHistoryBehindAsync(cancellationToken);
        if (!behind.IsAvailable || behind.Value)
        {
            return new TripDistanceSummary(0, Skipped: true);
        }

        var now = timeProvider.GetUtcNow();
        var settledBefore = now - options.SettleDelay;
        var notBefore = now - options.MaxAge;
        var trips = await db.Trips.AsNoTracking()
            .Where(t => t.DistanceM == null && t.EndedAt != null && t.EndedAt < settledBefore && t.EndedAt > notBefore)
            .OrderBy(t => t.EndedAt)
            .ThenBy(t => t.Id)
            .Take(options.BatchSize)
            .Select(t => new { t.Id, t.StartedAt, EndedAt = t.EndedAt!.Value })
            .ToListAsync(cancellationToken);

        var measured = 0;
        foreach (var trip in trips)
        {
            var length = await history.MeasureTripAsync(
                trip.Id,
                trip.StartedAt - PositionTolerance,
                trip.EndedAt + PositionTolerance,
                options.SimplifyToleranceM,
                cancellationToken);
            int? meters = (int)Math.Round(length, MidpointRounding.AwayFromZero);
            measured += await db.Trips
                .Where(t => t.Id == trip.Id && t.DistanceM == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(t => t.DistanceM, meters).SetProperty(t => t.UpdatedAt, now),
                    cancellationToken);
        }

        return new TripDistanceSummary(measured, Skipped: false);
    }
}
