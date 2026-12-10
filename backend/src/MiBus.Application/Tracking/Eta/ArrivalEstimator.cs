using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Projection;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Tracking.Eta;

public sealed record LineArrivalEstimate(int BusesInService, NextBusResponse? NextBus);

public sealed partial class ArrivalEstimator(
    LiveLineCache store,
    IRouteProjectionSource routes,
    EtaOptions options,
    LiveBusOptions liveOptions,
    TimeProvider timeProvider,
    ILogger<ArrivalEstimator> logger)
{
    public async Task<IReadOnlyDictionary<LiveLineKey, LineArrivalEstimate>?> EstimateAsync(
        IReadOnlyList<LiveLineKey> lines,
        double lat,
        double lng,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return await store.IsAvailableAsync(cancellationToken) ? new Dictionary<LiveLineKey, LineArrivalEstimate>() : null;
        }

        var read = await store.GetLinesAsync(lines, cancellationToken);
        if (!read.IsAvailable)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var passengers = new Dictionary<(Guid TenantId, Guid RouteId), RouteProjection?>();
        var estimates = new Dictionary<LiveLineKey, LineArrivalEstimate>();
        for (var index = 0; index < lines.Count; index++)
        {
            var key = lines[index];
            var states = read.Value[index].Where(state => state.LineId == key.LineId && state.Direction == key.Direction).ToList();
            NextBusResponse? next = null;
            foreach (var bus in states.Where(state => options.IsUsable(state, now)))
            {
                var passenger = await PassengerOnAsync(passengers, bus, lat, lng, cancellationToken);
                if (passenger is not { } projection || bus.ProgressM >= projection.ProgressM)
                {
                    continue;
                }

                var candidate = ToNextBus(bus, EtaMath.Estimate(bus, projection, options), now);
                if (next is null || IsSooner(candidate, next))
                {
                    next = candidate;
                }
            }

            estimates[key] = new LineArrivalEstimate(states.Count(state => now - state.RecordedAt <= options.MaxReportAge), next);
        }

        return estimates;
    }

    private async ValueTask<RouteProjection?> PassengerOnAsync(
        Dictionary<(Guid TenantId, Guid RouteId), RouteProjection?> passengers,
        LiveBusState bus,
        double lat,
        double lng,
        CancellationToken cancellationToken)
    {
        var key = (bus.TenantId, bus.RouteId);
        if (passengers.TryGetValue(key, out var cached))
        {
            return cached;
        }

        RouteProjection? projection = null;
        try
        {
            if (await routes.GetAsync(bus.TenantId, bus.RouteId, cancellationToken) is { } route)
            {
                projection = route.Project(lat, lng);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRouteUnavailable(logger, exception, bus.RouteId);
        }

        passengers[key] = projection;
        return projection;
    }

    private NextBusResponse ToNextBus(LiveBusState bus, BusEtaEstimate estimate, DateTimeOffset now) =>
        new(
            bus.BusId,
            bus.InternalNumber,
            estimate.EtaSeconds,
            estimate.DistanceM,
            LiveBusMessages.CurrentOccupancy(bus, now, liveOptions.OccupancyStaleAfter),
            LiveBusMessages.RoundCoordinate(bus.Lat),
            LiveBusMessages.RoundCoordinate(bus.Lng),
            bus.RecordedAt);

    private static bool IsSooner(NextBusResponse candidate, NextBusResponse current) =>
        candidate.EtaSeconds != current.EtaSeconds
            ? candidate.EtaSeconds < current.EtaSeconds
            : candidate.DistanceM != current.DistanceM
                ? candidate.DistanceM < current.DistanceM
                : candidate.BusId.CompareTo(current.BusId) < 0;

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo cargar la ruta {RouteId} para las llegadas; se omiten sus buses.")]
    private static partial void LogRouteUnavailable(ILogger logger, Exception exception, Guid routeId);
}

internal readonly record struct BusEtaEstimate(int DistanceM, int EtaSeconds, double SpeedKmh);

internal static class EtaMath
{
    public static BusEtaEstimate Estimate(LiveBusState bus, RouteProjection passenger, EtaOptions options)
    {
        var distance = Meters(passenger.ProgressM - bus.ProgressM!.Value);
        var speed = options.SpeedKmhFor(bus);
        return new BusEtaEstimate(distance, EtaOptions.Seconds(distance, speed), speed);
    }

    public static int Meters(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
