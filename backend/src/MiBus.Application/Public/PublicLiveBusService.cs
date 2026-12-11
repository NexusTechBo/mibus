using MiBus.Application.Common;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Public;

public sealed record PublicLiveBusResponse(
    Guid BusId,
    Guid LineId,
    Direction Direction,
    double Lat,
    double Lng,
    double? SpeedKmh,
    double? Heading,
    DateTimeOffset RecordedAt,
    string? InternalNumber,
    string? Plate,
    int? ProgressM,
    int? RouteLengthM,
    double? AvgSpeedKmh,
    OccupancyLevel? Occupancy,
    Guid? RouteId);

public sealed class PublicLiveBusService(
    IPublicLineDirectory lines,
    LiveLineCache store,
    TimeProvider timeProvider,
    LiveBusOptions options,
    EtaOptions etaOptions)
{
    public async Task<IReadOnlyList<PublicLiveBusResponse>?> ListAsync(Guid lineId, Direction? direction, CancellationToken cancellationToken)
    {
        RequestErrors.EnsureDefinedDirection(direction);
        if (!await lines.IsPublicAsync(lineId, cancellationToken))
        {
            return null;
        }

        Direction[] directions = direction is { } only ? [only] : [Direction.Outbound, Direction.Inbound];
        var now = timeProvider.GetUtcNow();
        var buses = new List<PublicLiveBusResponse>();
        foreach (var current in directions)
        {
            var read = await store.GetLineAsync(lineId, current, cancellationToken);
            if (!read.IsAvailable)
            {
                throw new LiveStateUnavailableException();
            }

            buses.AddRange(read.Value.Select(state => ToResponse(state, now)));
        }

        return [.. buses.OrderBy(bus => bus.Direction).ThenBy(bus => bus.BusId)];
    }

    private PublicLiveBusResponse ToResponse(LiveBusState state, DateTimeOffset now)
    {
        var moved = LiveBusMessages.ToBusMoved(state, now, options.OccupancyStaleAfter, etaOptions.MaxOffRouteM);
        return new PublicLiveBusResponse(
            moved.BusId,
            moved.LineId,
            moved.Direction,
            moved.Lat,
            moved.Lng,
            moved.SpeedKmh,
            moved.Heading,
            moved.RecordedAt,
            moved.InternalNumber,
            moved.Plate,
            moved.ProgressM,
            moved.RouteLengthM,
            moved.AvgSpeedKmh,
            moved.Occupancy,
            moved.RouteId);
    }
}
