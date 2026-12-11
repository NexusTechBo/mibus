using MiBus.Application.Tracking.Contracts;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public static class LiveBusMessages
{
    public const int CoordinateDecimals = 5;

    public static BusMoved ToBusMoved(LiveBusState state, DateTimeOffset now, TimeSpan occupancyStaleAfter, double? maxOffRouteM)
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
            RoundedProgress(state, maxOffRouteM),
            state.RouteLengthM,
            state.AvgSpeedKmh is { } speed ? Math.Round(speed, 1, MidpointRounding.AwayFromZero) : null,
            CurrentOccupancy(state, now, occupancyStaleAfter),
            state.RouteId);
    }

    public static LineBusMoved ToLineBusMoved(BusMoved busMoved)
    {
        ArgumentNullException.ThrowIfNull(busMoved);
        return new LineBusMoved(
            busMoved.BusId,
            busMoved.Lat,
            busMoved.Lng,
            busMoved.SpeedKmh,
            busMoved.Heading,
            busMoved.RecordedAt,
            busMoved.InternalNumber,
            busMoved.ProgressM,
            busMoved.AvgSpeedKmh,
            busMoved.Occupancy,
            busMoved.RouteId);
    }

    public static bool IsOffRoute(LiveBusState state, double maxOffRouteM)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.OffRouteM > maxOffRouteM;
    }

    private static int? RoundedProgress(LiveBusState state, double? maxOffRouteM) =>
        state.ProgressM is { } progress && !(maxOffRouteM is { } limit && IsOffRoute(state, limit))
            ? (int)Math.Round(progress, MidpointRounding.AwayFromZero)
            : null;

    public static double RoundCoordinate(double value) => Math.Round(value, CoordinateDecimals, MidpointRounding.AwayFromZero);

    public static OccupancyLevel? CurrentOccupancy(LiveBusState state, DateTimeOffset now, TimeSpan occupancyStaleAfter)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state is { Occupancy: { } level, OccupancyAt: { } at } && now - at <= occupancyStaleAfter ? level : null;
    }
}
