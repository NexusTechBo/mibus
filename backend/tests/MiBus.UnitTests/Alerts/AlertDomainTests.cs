using MiBus.Domain;
using MiBus.Domain.Alerts;
using MiBus.Domain.Common;

namespace MiBus.UnitTests.Alerts;

public sealed class AlertDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Thresholds_HaveTheDocumentedDefaults()
    {
        var defaults = AlertThresholds.Default;

        Assert.Equal(new AlertThresholds(true, 300, 3, true, 10, 300, true, 2), defaults);
        Assert.Equal(TimeSpan.FromMinutes(10), defaults.LongestDuration);
    }

    [Theory]
    [InlineData(99, 3, 10, 300, 2)]
    [InlineData(2001, 3, 10, 300, 2)]
    [InlineData(300, 0, 10, 300, 2)]
    [InlineData(300, 31, 10, 300, 2)]
    [InlineData(300, 3, 2, 300, 2)]
    [InlineData(300, 3, 61, 300, 2)]
    [InlineData(300, 3, 10, 99, 2)]
    [InlineData(300, 3, 10, 1001, 2)]
    [InlineData(300, 3, 10, 300, 0)]
    [InlineData(300, 3, 10, 300, 31)]
    public void Settings_RejectValuesOutOfRange(int offRouteM, int offRouteMinutes, int stoppedMinutes, int terminalRadiusM, int noSignalMinutes) =>
        Assert.Throws<DomainException>(() => AlertSettings.Create(
            new AlertThresholds(true, offRouteM, offRouteMinutes, true, stoppedMinutes, terminalRadiusM, true, noSignalMinutes)));

    [Fact]
    public void Settings_UpdateReportsWhetherSomethingChanged()
    {
        var settings = AlertSettings.Create(AlertThresholds.Default);

        Assert.False(settings.Update(AlertThresholds.Default));
        Assert.True(settings.Update(AlertThresholds.Default with { StoppedMinutes = 15 }));
        Assert.Equal(15, settings.Thresholds.StoppedMinutes);
    }

    [Fact]
    public void Open_KeepsTheStartNoLaterThanTheOpening_AndBuildsThePoint()
    {
        var alert = Alert.Open(
            new AlertOpening(
                AlertType.OffRoute,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Direction.Outbound,
                Now.AddMinutes(1),
                PeakOffRouteM: 540,
                LandmarkName: "  Plaza Colón  ",
                Lat: -17.39,
                Lng: -66.15),
            Now);

        Assert.Equal(Now, alert.StartedAt);
        Assert.Equal(AlertStatus.Open, alert.Status);
        Assert.Equal("Plaza Colón", alert.LandmarkName);
        Assert.Equal((-66.15, -17.39, 4326), (alert.Location!.X, alert.Location.Y, alert.Location.SRID));
    }

    [Fact]
    public void Open_RequiresTheOperationIds() =>
        Assert.Throws<DomainException>(() => Alert.Open(
            new AlertOpening(AlertType.NoSignal, Guid.Empty, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), null, null, Now),
            Now));

    [Fact]
    public void Note_IsTrimmedEmptyIsNull_AndLongNotesAreRejected()
    {
        Assert.Equal("Llamé al chofer", Alert.NormalizeNote("  Llamé al chofer \n"));
        Assert.Null(Alert.NormalizeNote("   "));
        Assert.Throws<DomainException>(() => Alert.NormalizeNote(new string('a', Alert.NoteMaxLength + 1)));
    }
}
