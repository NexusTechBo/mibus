using MiBus.Domain.Alerts;
using NetTopologySuite.Geometries;

namespace MiBus.Application.Tracking.History;

public sealed record ShiftActivity(DateTimeOffset LastRecordedAt, DateTimeOffset LastReceivedAt);

public sealed record TrackSelection(
    Guid ShiftId,
    Guid? TripId,
    DateTimeOffset From,
    DateTimeOffset To,
    double SimplifyToleranceM);

public sealed record RecordedTrack(int PointCount, LineString? Line)
{
    public static RecordedTrack Empty { get; } = new(0, null);
}

public sealed record TripConditionQuery(
    IReadOnlyCollection<Guid> TripIds,
    DateTimeOffset Since,
    DateTimeOffset Until,
    int OffRouteM,
    int StoppedToleranceM);

public interface IPositionHistory
{
    Task<IReadOnlyDictionary<Guid, ShiftActivity>> LastActivityAsync(
        IReadOnlyCollection<Guid> shiftIds,
        DateTimeOffset recordedSince,
        CancellationToken cancellationToken);

    Task<double> MeasureTripAsync(
        Guid tripId,
        DateTimeOffset from,
        DateTimeOffset to,
        double simplifyToleranceM,
        CancellationToken cancellationToken);

    Task<RecordedTrack> ReadTrackAsync(TrackSelection selection, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, TripConditions>> RecentTripConditionsAsync(
        TripConditionQuery query,
        CancellationToken cancellationToken);
}
