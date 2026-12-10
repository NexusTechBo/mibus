using MiBus.Application.Tracking.Contracts;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public static class LiveBusMessages
{
    public const int CoordinateDecimals = 5;

    public static BusMoved ToBusMoved(LiveBusState state, DateTimeOffset now, TimeSpan occupancyStaleAfter)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new BusMoved(
            state.BusId,
            state.LineId,
            state.Direction,
            RoundCoordinate(state.Lat),
            RoundCoordinate(state.Lng),
            state.SpeedKmh,
            state.Heading,
            state.RecordedAt,
            state.InternalNumber,
            state.Plate,
            state.ProgressM is { } progress ? (int)Math.Round(progress, MidpointRounding.AwayFromZero) : null,
            state.RouteLengthM,
            state.AvgSpeedKmh is { } speed ? Math.Round(speed, 1, MidpointRounding.AwayFromZero) : null,
            CurrentOccupancy(state, now, occupancyStaleAfter),
            state.RouteId);
    }

    public static double RoundCoordinate(double value) => Math.Round(value, CoordinateDecimals, MidpointRounding.AwayFromZero);

    public static OccupancyLevel? CurrentOccupancy(LiveBusState state, DateTimeOffset now, TimeSpan occupancyStaleAfter)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state is { Occupancy: { } level, OccupancyAt: { } at } && now - at <= occupancyStaleAfter ? level : null;
    }
}
