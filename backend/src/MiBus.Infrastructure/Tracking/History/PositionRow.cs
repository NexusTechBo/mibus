using MiBus.Application.Tracking;

namespace MiBus.Infrastructure.Tracking.History;

public sealed record PositionRow(
    Guid TenantId,
    Guid BusId,
    Guid ShiftId,
    Guid TripId,
    DateTimeOffset RecordedAt,
    DateTimeOffset ReceivedAt,
    double Lat,
    double Lng,
    float? SpeedKmh,
    float? Heading,
    float AccuracyM,
    int? ProgressM,
    int? OffRouteM)
{
    public static List<PositionRow> From(ProcessedBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var rows = new List<PositionRow>(batch.Positions.Count);
        foreach (var processed in batch.Positions)
        {
            if (processed.Outcome != PositionOutcome.Accepted || processed.TripId is not { } tripId)
            {
                continue;
            }

            var position = processed.Position;
            rows.Add(new PositionRow(
                batch.Sender.TenantId,
                batch.Sender.BusId,
                batch.Sender.ShiftId,
                tripId,
                position.RecordedAt.ToUniversalTime(),
                batch.ReceivedAt.ToUniversalTime(),
                position.Lat,
                position.Lng,
                position.SpeedKmh is { } speed ? (float)speed : null,
                position.Heading is { } heading ? NormalizeHeading(heading) : null,
                (float)position.AccuracyM,
                Meters(processed.ProgressM),
                Meters(processed.OffRouteM)));
        }

        return rows;
    }

    private static float NormalizeHeading(double heading)
    {
        var value = (float)heading;
        return value >= 360f ? 0f : value;
    }

    private static int? Meters(double? value) =>
        value is { } meters && double.IsFinite(meters)
            ? Math.Max(0, (int)Math.Round(meters, MidpointRounding.AwayFromZero))
            : null;
}
