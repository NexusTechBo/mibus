using FluentValidation;
using MiBus.Application.Public;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Projection;
using MiBus.Domain;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Tracking.Eta;

public sealed partial class EtaService(
    IPublicLineDirectory lines,
    ILiveBusStore store,
    IRouteProjectionSource routes,
    IValidator<LineEtaQuery> validator,
    EtaOptions options,
    LiveBusOptions liveOptions,
    TimeProvider timeProvider,
    ILogger<EtaService> logger)
{
    public async Task<LineEtaResponse?> GetAsync(Guid lineId, LineEtaQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var direction = query.Dir!.Value;
        var lat = query.Lat!.Value;
        var lng = query.Lng!.Value;
        if (!await lines.IsPublicAsync(lineId, cancellationToken))
        {
            return null;
        }

        var read = await store.GetLineAsync(lineId, direction, cancellationToken);
        if (!read.IsAvailable)
        {
            throw new LiveStateUnavailableException();
        }

        var now = timeProvider.GetUtcNow();
        var candidates = read.Value
            .Where(state => state.LineId == lineId && state.Direction == direction && options.IsUsable(state, now))
            .ToList();
        if (candidates.Count == 0)
        {
            return Empty(lineId, direction, now);
        }

        var groups = new List<RouteGroup>();
        var failures = 0;
        foreach (var group in candidates.GroupBy(state => (state.TenantId, state.RouteId)))
        {
            ProjectedRoute? route;
            try
            {
                route = await routes.GetAsync(group.Key.TenantId, group.Key.RouteId, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures++;
                LogRouteUnavailable(logger, exception, group.Key.RouteId);
                continue;
            }

            if (route is not null)
            {
                groups.Add(new RouteGroup(group.Key.RouteId, route, [.. group], route.Project(lat, lng)));
            }
        }

        if (groups.Count == 0)
        {
            return failures > 0 ? throw new LiveStateUnavailableException() : Empty(lineId, direction, now);
        }

        var primary = groups
            .OrderByDescending(group => group.Buses.Count)
            .ThenByDescending(group => group.Buses.Max(bus => bus.TripSequence))
            .ThenBy(group => group.RouteId)
            .First();

        var buses = groups
            .SelectMany(group => group.Buses
                .Where(bus => bus.ProgressM < group.Passenger.ProgressM)
                .Select(bus => ToBus(bus, group, now)))
            .OrderBy(bus => bus.EtaSeconds)
            .ThenBy(bus => bus.DistanceM)
            .ThenBy(bus => bus.BusId)
            .Take(options.MaxBuses)
            .ToList();

        var distanceToRoute = primary.Passenger.OffRouteM;
        return new LineEtaResponse(
            lineId,
            direction,
            primary.RouteId,
            primary.Route.LengthM,
            Meters(primary.Passenger.ProgressM),
            Meters(distanceToRoute),
            distanceToRoute > options.FarFromRouteM,
            now,
            buses);
    }

    private BusEtaResponse ToBus(LiveBusState bus, RouteGroup group, DateTimeOffset now)
    {
        var distance = Meters(group.Passenger.ProgressM - bus.ProgressM!.Value);
        var speed = options.SpeedKmhFor(bus);
        return new BusEtaResponse(
            bus.BusId,
            bus.InternalNumber,
            bus.Plate,
            group.RouteId,
            Meters(bus.ProgressM.Value),
            distance,
            EtaOptions.Seconds(distance, speed),
            Math.Round(speed, 1, MidpointRounding.AwayFromZero),
            LiveBusMessages.CurrentOccupancy(bus, now, liveOptions.OccupancyStaleAfter),
            bus.RecordedAt);
    }

    private static LineEtaResponse Empty(Guid lineId, Direction direction, DateTimeOffset now) =>
        new(lineId, direction, null, null, null, null, false, now, []);

    private static int Meters(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private sealed record RouteGroup(Guid RouteId, ProjectedRoute Route, IReadOnlyList<LiveBusState> Buses, RouteProjection Passenger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo cargar la ruta {RouteId} para el ETA; se omiten sus buses.")]
    private static partial void LogRouteUnavailable(ILogger logger, Exception exception, Guid routeId);
}
