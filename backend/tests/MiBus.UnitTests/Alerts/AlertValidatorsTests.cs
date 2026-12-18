using MiBus.Application.Alerts;

namespace MiBus.UnitTests.Alerts;

public sealed class AlertValidatorsTests
{
    [Fact]
    public void Settings_DefaultsAndVersionZero_AreValid() =>
        Assert.True(new UpdateAlertSettingsRequestValidator().Validate(Settings()).IsValid);

    [Fact]
    public void Settings_OutOfRange_NamesEachField()
    {
        var result = new UpdateAlertSettingsRequestValidator().Validate(
            Settings() with { OffRouteM = 50, OffRouteMinutes = 31, StoppedMinutes = 2, TerminalRadiusM = 1001, NoSignalMinutes = 0 });

        Assert.Equal(
            ["OffRouteM", "OffRouteMinutes", "StoppedMinutes", "TerminalRadiusM", "NoSignalMinutes"],
            result.Errors.Select(error => error.PropertyName));
        Assert.Equal("La distancia fuera de ruta debe estar entre 100 y 2000 m.", result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Acknowledge_AcceptsNoNoteAndUpTo500CharactersAfterTrimming()
    {
        var validator = new AcknowledgeAlertRequestValidator();

        Assert.True(validator.Validate(new AcknowledgeAlertRequest(null)).IsValid);
        Assert.True(validator.Validate(new AcknowledgeAlertRequest("  " + new string('a', 500) + "  ")).IsValid);
        var error = Assert.Single(validator.Validate(new AcknowledgeAlertRequest(new string('a', 501))).Errors);
        Assert.Equal("La nota no puede tener más de 500 caracteres.", error.ErrorMessage);
    }

    [Theory]
    [InlineData("2026-12-15T08:00:00-04:00", true)]
    [InlineData("2026-12-15T12:00:00Z", true)]
    [InlineData("2026-12-15T08:00:00", false)]
    [InlineData("2026-12-15", false)]
    public void List_RequiresTheTimeZoneInDates(string text, bool valid)
    {
        var validator = new AlertListQueryValidator();
        var value = DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(valid, validator.Validate(new AlertListQuery(From: value, FromText: text)).IsValid);
        Assert.Equal(valid, validator.Validate(new AlertListQuery(To: value, ToText: text)).IsValid);
    }

    [Fact]
    public void List_RejectsAnInvertedRangeAndEmptyIds()
    {
        var from = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var result = new AlertListQueryValidator().Validate(new AlertListQuery(
            From: from,
            To: from.AddHours(-1),
            LineId: Guid.Empty,
            BusId: Guid.Empty,
            FromText: "2026-12-15T12:00:00Z",
            ToText: "2026-12-15T11:00:00Z"));

        Assert.Equal(["to", "LineId", "BusId"], result.Errors.Select(error => error.PropertyName));
    }

    private static UpdateAlertSettingsRequest Settings() => new(true, 300, 3, true, 10, 300, true, 2, 0);
}
