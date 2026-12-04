using MiBus.Application.Tracking.Contracts;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public static class LiveBusMessages
{
    public static BusMoved ToBusMoved(LiveBusState state, DateTimeOffset now, TimeSpan occupancyStaleAfter)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new BusMoved(
            state.BusId,
            state.LineId,
            state.Direction,
            state.Lat,
            state.Lng,
            state.SpeedKmh,
            state.Heading,
            state.RecordedAt,
            state.InternalNumber,
            state.Plate,
            state.ProgressM is { } progress ? (int)Math.Round(progress, MidpointRounding.AwayFromZero) : null,
            state.RouteLengthM,
            state.AvgSpeedKmh is { } speed ? Math.Round(speed, 1, MidpointRounding.AwayFromZero) : null,
            CurrentOccupancy(state, now, occupancyStaleAfter));
    }

    public static OccupancyLevel? CurrentOccupancy(LiveBusState state, DateTimeOffset now, TimeSpan occupancyStaleAfter)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state is { Occupancy: { } level, OccupancyAt: { } at } && now - at <= occupancyStaleAfter ? level : null;
    }
}
