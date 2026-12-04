using System.Globalization;
using System.Text;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using StackExchange.Redis;

namespace MiBus.Infrastructure.Tracking.Live;

internal static class LiveBusHash
{
    public const string TenantId = "tenantId";
    public const string LineId = "lineId";
    public const string Direction = "direction";
    public const string ShiftId = "shiftId";
    public const string TripId = "tripId";
    public const string TripSequence = "tripSeq";
    public const string RouteId = "routeId";
    public const string RouteLengthM = "routeLengthM";
    public const string InternalNumber = "internalNumber";
    public const string Plate = "plate";
    public const string Lat = "lat";
    public const string Lng = "lng";
    public const string RecordedAtMs = "recordedAtMs";
    public const string SpeedKmh = "speedKmh";
    public const string Heading = "heading";
    public const string ProgressM = "progressM";
    public const string OffRouteM = "offRouteM";
    public const string AvgSpeedKmh = "avgSpeedKmh";
    public const string Samples = "samples";
    public const string Occupancy = "occupancy";
    public const string OccupancyAtMs = "occupancyAtMs";
    public const string ReceivedAtMs = "receivedAtMs";

    public static IReadOnlyList<KeyValuePair<string, string>> PositionFields(LiveBusState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return
        [
            new(TenantId, Format(state.TenantId)),
            new(LineId, Format(state.LineId)),
            new(Direction, state.Direction.ToString()),
            new(ShiftId, Format(state.ShiftId)),
            new(TripId, Format(state.TripId)),
            new(TripSequence, Format(state.TripSequence)),
            new(RouteId, Format(state.RouteId)),
            new(RouteLengthM, Format(state.RouteLengthM)),
            new(InternalNumber, state.InternalNumber),
            new(Plate, state.Plate),
            new(Lat, Format(state.Lat)),
            new(Lng, Format(state.Lng)),
            new(RecordedAtMs, Format(state.RecordedAt)),
            new(SpeedKmh, Format(state.SpeedKmh)),
            new(Heading, Format(state.Heading)),
            new(ProgressM, Format(state.ProgressM)),
            new(OffRouteM, Format(state.OffRouteM)),
            new(AvgSpeedKmh, Format(state.AvgSpeedKmh)),
            new(Samples, FormatSamples(state.Samples)),
            new(ReceivedAtMs, Format(state.ReceivedAt)),
        ];
    }

    public static LiveBusState? Parse(Guid busId, HashEntry[] entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Length == 0)
        {
            return null;
        }

        var fields = new Dictionary<string, string>(entries.Length, StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            fields[entry.Name.ToString()] = entry.Value.ToString();
        }

        return Parse(busId, fields);
    }

    public static LiveBusState? Parse(Guid busId, IReadOnlyDictionary<string, string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (!TryGuid(fields, TenantId, out var tenantId)
            || !TryGuid(fields, LineId, out var lineId)
            || !TryEnum<Direction>(fields, Direction, out var direction)
            || !TryGuid(fields, ShiftId, out var shiftId)
            || !TryGuid(fields, TripId, out var tripId)
            || Int(fields, TripSequence) is not { } tripSequence
            || !TryGuid(fields, RouteId, out var routeId)
            || Double(fields, Lat) is not { } lat
            || Double(fields, Lng) is not { } lng
            || Time(fields, RecordedAtMs) is not { } recordedAt)
        {
            return null;
        }

        return new LiveBusState
        {
            BusId = busId,
            TenantId = tenantId,
            LineId = lineId,
            Direction = direction,
            ShiftId = shiftId,
            TripId = tripId,
            TripSequence = tripSequence,
            RouteId = routeId,
            RouteLengthM = Int(fields, RouteLengthM),
            InternalNumber = fields.GetValueOrDefault(InternalNumber, string.Empty),
            Plate = fields.GetValueOrDefault(Plate, string.Empty),
            Lat = lat,
            Lng = lng,
            RecordedAt = recordedAt,
            SpeedKmh = Double(fields, SpeedKmh),
            Heading = Double(fields, Heading),
            ProgressM = Double(fields, ProgressM),
            OffRouteM = Double(fields, OffRouteM),
            AvgSpeedKmh = Double(fields, AvgSpeedKmh),
            Samples = ParseSamples(fields.GetValueOrDefault(Samples)),
            Occupancy = TryEnum<OccupancyLevel>(fields, Occupancy, out var occupancy) ? occupancy : null,
            OccupancyAt = Time(fields, OccupancyAtMs),
            ReceivedAt = Time(fields, ReceivedAtMs),
        };
    }

    public static string Format(Guid value) => value.ToString("D");

    public static string Format(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public static string Format(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;

    public static string Format(DateTimeOffset? value) =>
        value?.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public static string FormatSamples(IReadOnlyList<ProgressSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        foreach (var sample in samples)
        {
            if (text.Length > 0)
            {
                text.Append(';');
            }

            text.Append(CultureInfo.InvariantCulture, $"{sample.RecordedAtMs}:{sample.ProgressM.ToString("R", CultureInfo.InvariantCulture)}");
        }

        return text.ToString();
    }

    public static IReadOnlyList<ProgressSample> ParseSamples(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var samples = new List<ProgressSample>();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf(':', StringComparison.Ordinal);
            if (separator > 0
                && long.TryParse(part.AsSpan(0, separator), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
                && double.TryParse(part.AsSpan(separator + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var progress))
            {
                samples.Add(new ProgressSample(ms, progress));
            }
        }

        return samples;
    }

    private static bool TryGuid(IReadOnlyDictionary<string, string> fields, string name, out Guid value)
    {
        value = Guid.Empty;
        return fields.TryGetValue(name, out var text) && Guid.TryParse(text, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryEnum<T>(IReadOnlyDictionary<string, string> fields, string name, out T value)
        where T : struct, Enum
    {
        value = default;
        return fields.TryGetValue(name, out var text) && Enum.TryParse(text, ignoreCase: false, out value) && Enum.IsDefined(value);
    }

    private static int? Int(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static double? Double(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out var text)
        && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
        && double.IsFinite(value)
            ? value
            : null;

    private static DateTimeOffset? Time(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out var text) && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : null;
}
