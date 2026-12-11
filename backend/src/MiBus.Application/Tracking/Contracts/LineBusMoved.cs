using System.Text.Json.Serialization;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Contracts;

public sealed record LineBusMoved(
    Guid BusId,
    double Lat,
    double Lng,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? SpeedKmh,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Heading,
    DateTimeOffset RecordedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InternalNumber = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ProgressM = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? AvgSpeedKmh = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OccupancyLevel? Occupancy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RouteId = null);
