using MiBus.Domain;

namespace MiBus.Application.Tracking.Ingestion;

public sealed record ShiftTripWindow(Guid TripId, int Sequence, Direction Direction, Guid RouteId, DateTimeOffset StartedAt);

public sealed record ShiftAssignment(
    Guid ShiftId,
    Guid TenantId,
    Guid DriverId,
    Guid BusId,
    Guid LineId,
    string InternalNumber,
    string Plate,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<ShiftTripWindow> Trips)
{
    public static readonly TimeSpan EarlyTolerance = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan LateTolerance = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan ClosedGrace = TimeSpan.FromMinutes(30);

    public bool IsActive => EndedAt is null;

    public bool AcceptsPositionsAt(DateTimeOffset now) => EndedAt is not { } endedAt || now - endedAt < ClosedGrace;

    public ShiftTripWindow? TripAt(DateTimeOffset recordedAt)
    {
        if (Trips.Count == 0 || recordedAt < StartedAt - EarlyTolerance || recordedAt > EndedAt + LateTolerance)
        {
            return null;
        }

        ShiftTripWindow? match = null;
        foreach (var trip in Trips.OrderBy(trip => trip.Sequence))
        {
            if (match is null || trip.StartedAt <= recordedAt)
            {
                match = trip;
            }
        }

        return match;
    }
}
