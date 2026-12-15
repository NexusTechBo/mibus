using MiBus.Application.Shifts;
using NetTopologySuite.Geometries;

namespace MiBus.UnitTests.Shifts;

public sealed class ShiftTrackTests
{
    [Fact]
    public void ALongLine_IsSampledToTheVertexCap_KeepingItsEnds()
    {
        var line = Line(12_001);

        var geometry = ShiftTrackService.ToGeometry(line)!;

        Assert.Equal(ShiftTrackService.MaxVertices, geometry.Coordinates.Count);
        Assert.Equal([-66.0, -17.0], geometry.Coordinates[0]);
        Assert.Equal(-66.0 + (12_000 * 0.00001), geometry.Coordinates[^1][0], 6);
        Assert.True(geometry.Coordinates.Zip(geometry.Coordinates.Skip(1)).All(pair => pair.First[0] < pair.Second[0]));
    }

    [Fact]
    public void ALineWithinTheCap_KeepsEveryVertex_RoundedToSixDecimals()
    {
        var geometry = ShiftTrackService.ToGeometry(new LineString([new Coordinate(-66.1234567, -17.3934561), new Coordinate(-66.12, -17.39)]))!;

        Assert.Equal([[-66.123457, -17.393456], [-66.12, -17.39]], geometry.Coordinates);
    }

    [Fact]
    public void NoLine_HasNoGeometry() => Assert.Null(ShiftTrackService.ToGeometry(null));

    [Theory]
    [InlineData(null, true)]
    [InlineData(0d, true)]
    [InlineData(50d, true)]
    [InlineData(50.5d, false)]
    [InlineData(-0.1d, false)]
    [InlineData(double.NaN, false)]
    public void TheToleranceMustBeBetweenZeroAnd50Meters(double? simplifyM, bool valid) =>
        Assert.Equal(valid, new ShiftTrackQueryValidator().Validate(new ShiftTrackQuery(SimplifyM: simplifyM)).IsValid);

    [Theory]
    [InlineData(null, true)]
    [InlineData("2026-12-15T12:00:00Z", true)]
    [InlineData("2026-12-15T08:00:00.1234567-04:00", true)]
    [InlineData("2026-12-15T08:00-0400", true)]
    [InlineData("2026-12-15T12:00:00", false)]
    [InlineData("2026-12-15", false)]
    public void SinceMustCarryAnOffset(string? since, bool valid) =>
        Assert.Equal(valid, new ShiftTrackQueryValidator().Validate(new ShiftTrackQuery(SinceText: since)).IsValid);

    private static LineString Line(int vertices) =>
        new([.. Enumerable.Range(0, vertices).Select(i => new Coordinate(-66.0 + (i * 0.00001), -17.0))]);
}
