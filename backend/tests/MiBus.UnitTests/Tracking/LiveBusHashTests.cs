using System.Globalization;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using MiBus.Infrastructure.Tracking.Live;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class LiveBusHashTests
{
    private static readonly LiveBusState Full = new()
    {
        BusId = BusId,
        TenantId = TenantId,
        LineId = LineId,
        Direction = Direction.Inbound,
        ShiftId = Shift1.ShiftId,
        TripId = Guid.NewGuid(),
        TripSequence = 3,
        RouteId = InboundRouteId,
        RouteLengthM = 4535,
        InternalNumber = "12",
        Plate = "9001XYZ",
        Lat = -17.393512345678,
        Lng = -66.157098765432,
        RecordedAt = Now.AddMilliseconds(123),
        SpeedKmh = 23.45,
        Heading = 270.5,
        ProgressM = 1830.25,
        OffRouteM = 12.75,
        AvgSpeedKmh = 18.2,
        Samples = [new(1_000, 10.5), new(31_000, 150.25)],
        Occupancy = OccupancyLevel.Seats,
        OccupancyAt = Now.AddMinutes(-3),
        ReceivedAt = Now.AddSeconds(1),
    };

    [Fact]
    public void PositionFields_RoundTrip_WithInvariantCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-BO");
        try
        {
            var fields = Stored(LiveBusHash.PositionFields(Full));
            fields[LiveBusHash.Occupancy] = "Seats";
            fields[LiveBusHash.OccupancyAtMs] = Now.AddMinutes(-3).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

            var parsed = LiveBusHash.Parse(BusId, fields);

            Assert.Equal("-17.393512345678", fields[LiveBusHash.Lat]);
            Assert.Equal("1000:10.5;31000:150.25", fields[LiveBusHash.Samples]);
            Assert.NotNull(parsed);
            Assert.Equal(Full with { Samples = parsed.Samples }, parsed);
            Assert.Equal(Full.Samples, parsed.Samples);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void PositionFields_NullValues_AreAbsentFieldsAndReadBackAsNull()
    {
        var sparse = Full with
        {
            RouteLengthM = null,
            SpeedKmh = null,
            Heading = null,
            ProgressM = null,
            OffRouteM = null,
            AvgSpeedKmh = null,
            Samples = [],
            Occupancy = null,
            OccupancyAt = null,
        };

        var written = LiveBusHash.PositionFields(sparse);
        var parsed = LiveBusHash.Parse(BusId, Stored(written));

        Assert.All(
            new[] { LiveBusHash.RouteLengthM, LiveBusHash.SpeedKmh, LiveBusHash.Heading, LiveBusHash.ProgressM, LiveBusHash.OffRouteM, LiveBusHash.AvgSpeedKmh, LiveBusHash.Samples },
            name => Assert.Equal(string.Empty, written.Single(field => field.Key == name).Value));
        Assert.DoesNotContain(written, field => field.Key is LiveBusHash.Occupancy or LiveBusHash.OccupancyAtMs);
        Assert.Equal(sparse with { Samples = parsed!.Samples }, parsed);
        Assert.Empty(parsed.Samples);
    }

    [Fact]
    public void PositionFields_NeverIncludeTheDriver()
    {
        Assert.DoesNotContain(LiveBusHash.PositionFields(Full), field => field.Key.Contains("driver", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(LiveBusHash.TenantId)]
    [InlineData(LiveBusHash.LineId)]
    [InlineData(LiveBusHash.ShiftId)]
    [InlineData(LiveBusHash.RecordedAtMs)]
    [InlineData(LiveBusHash.Lat)]
    public void Parse_WithoutARequiredField_IsNull(string missing)
    {
        var fields = Stored(LiveBusHash.PositionFields(Full));
        fields.Remove(missing);

        Assert.Null(LiveBusHash.Parse(BusId, fields));
    }

    [Fact]
    public void Parse_OccupancyOnlyHash_IsNull()
    {
        var fields = new Dictionary<string, string>
        {
            [LiveBusHash.ShiftId] = Shift1.ShiftId.ToString(),
            [LiveBusHash.Occupancy] = "Full",
            [LiveBusHash.OccupancyAtMs] = "1",
        };

        Assert.Null(LiveBusHash.Parse(BusId, fields));
    }

    [Fact]
    public void Parse_InvalidEnumValues_AreIgnored()
    {
        var fields = Stored(LiveBusHash.PositionFields(Full));
        fields[LiveBusHash.Occupancy] = "7";

        Assert.Null(LiveBusHash.Parse(BusId, fields)!.Occupancy);

        fields[LiveBusHash.Direction] = "7";
        Assert.Null(LiveBusHash.Parse(BusId, fields));
    }

    private static Dictionary<string, string> Stored(IEnumerable<KeyValuePair<string, string>> fields) =>
        fields.Where(field => field.Value.Length > 0).ToDictionary(field => field.Key, field => field.Value, StringComparer.Ordinal);
}
