using System.Globalization;
using FluentValidation;
using MiBus.Application.Common;
using MiBus.Application.Reports;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.Domain.Alerts;
using MiBus.Domain.Common;
using MiBus.Domain.Shifts;
using MiBus.UnitTests.Tracking;

namespace MiBus.UnitTests.Reports;

public sealed class ReportRulesTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-17T15:00:00Z", CultureInfo.InvariantCulture);
    private static readonly DateOnly Today = new(2026, 12, 17);

    [Theory]
    [InlineData(1600, 2000, true)]
    [InlineData(1599, 2000, false)]
    [InlineData(2000, 2000, true)]
    [InlineData(0, 2000, false)]
    [InlineData(100, 0, false)]
    public void ATripIsComplete_WhenItCoveredAtLeast80PercentOfTheRoute(int coveredM, int routeLengthM, bool complete) =>
        Assert.Equal(complete, TripCompletion.IsComplete(coveredM, routeLengthM, TripCompletion.DefaultRatio));

    [Theory]
    [InlineData(2000, 1000)]
    [InlineData(4535, 2268)]
    [InlineData(0, 0)]
    public void TheMidpoint_IsHalfTheRouteRoundedUp(int routeLengthM, int midpointM) =>
        Assert.Equal(midpointM, TripCompletion.MidpointM(routeLengthM));

    [Fact]
    public void RecordingAMeasurement_DecidesCompletion_AndRequiresAnEndedTrip()
    {
        var startedAt = Now.AddHours(-1);
        var shift = Shift.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Direction.Outbound, Guid.NewGuid(), startedAt);
        var open = shift.Trips[0];

        Assert.Throws<DomainException>(() => open.RecordMeasurement(new TripMeasurement(100, 100, null), 2000, 0.8, Now));

        shift.SwitchDirection(Direction.Inbound, Guid.NewGuid(), startedAt.AddMinutes(50));
        shift.End(Now);
        var midCrossedAt = startedAt.AddMinutes(25).ToOffset(TimeSpan.FromHours(-4));
        shift.Trips[0].RecordMeasurement(new TripMeasurement(2100, 1700, midCrossedAt), 2000, 0.8, Now);
        shift.Trips[1].RecordMeasurement(new TripMeasurement(900, 700, null), 2000, 0.8, Now);

        Assert.Equal((2100, 1700, true, (DateTimeOffset?)midCrossedAt, (DateTimeOffset?)Now), (
            shift.Trips[0].DistanceM, shift.Trips[0].CoveredM, shift.Trips[0].Completed, shift.Trips[0].MidCrossedAt, shift.Trips[0].MeasuredAt));
        Assert.Equal(TimeSpan.Zero, shift.Trips[0].MidCrossedAt!.Value.Offset);
        Assert.Equal((false, (DateTimeOffset?)null), (shift.Trips[1].Completed, shift.Trips[1].MidCrossedAt));
        Assert.Throws<DomainException>(() => shift.Trips[1].RecordMeasurement(new TripMeasurement(-1, 0, null), 2000, 0.8, Now));
    }

    [Fact]
    public void WithoutARouteLength_ATripIsNeverComplete_NorCrossesTheMidpoint()
    {
        var crossedAt = Now.AddMinutes(-20);

        var metrics = TripCompletion.Evaluate(new TripMeasurement(1500, 1400, crossedAt), 0, TripCompletion.DefaultRatio);
        var measured = TripCompletion.Evaluate(new TripMeasurement(1500, 1400, crossedAt), 1600, TripCompletion.DefaultRatio);

        Assert.Equal(new TripMetrics(1500, 1400, false, null), metrics);
        Assert.Equal(new TripMetrics(1500, 1400, true, crossedAt), measured);
        Assert.Throws<DomainException>(() => TripCompletion.Evaluate(new TripMeasurement(10, -1, null), 1600, 0.8));
    }

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(0.8, true)]
    [InlineData(1.0, true)]
    [InlineData(0.4, false)]
    [InlineData(1.1, false)]
    [InlineData(double.NaN, false)]
    public void TheCompletionRatio_MustBeBetweenHalfAndTheWholeRoute(double ratio, bool valid) =>
        Assert.Equal(valid, new TripMetricsOptions { CompletionRatio = ratio }.IsValid);

    [Theory]
    [InlineData("05:59", null)]
    [InlineData("06:00", "06-09")]
    [InlineData("08:59", "06-09")]
    [InlineData("09:00", "09-12")]
    [InlineData("12:00", "12-17")]
    [InlineData("17:00", "17-21")]
    [InlineData("20:59", "17-21")]
    [InlineData("21:00", null)]
    public void HeadwayBands_IncludeTheirStart_AndExcludeTheirEnd(string localTime, string? band) =>
        Assert.Equal(band, HeadwayBands.Find(TimeOnly.Parse(localTime, CultureInfo.InvariantCulture))?.Key);

    [Fact]
    public void HeadwayBands_AreReturnedWithLocalHoursAndASpanishLabel()
    {
        var band = HeadwayBands.All[0].ToResponse();

        Assert.Equal(("06-09", "06:00", "09:00"), (band.Key, band.FromLocal, band.ToLocal));
        Assert.Equal("Pico de la mañana (06:00–09:00)", band.Label);
    }

    [Fact]
    public void ADayOfTheReport_IsTheLaPazCalendarDay_So2330LocalStaysInTheSameDay()
    {
        var date = new DateOnly(2026, 12, 16);
        var start = BoliviaTime.StartOfDay(date);
        var end = BoliviaTime.StartOfDay(date.AddDays(1));
        var lateTrip = DateTimeOffset.Parse("2026-12-17T03:30:00Z", CultureInfo.InvariantCulture);

        Assert.Equal(DateTimeOffset.Parse("2026-12-16T04:00:00Z", CultureInfo.InvariantCulture), start);
        Assert.True(lateTrip >= start && lateTrip < end);
        Assert.Equal(date, DateOnly.FromDateTime(BoliviaTime.ToLocal(lateTrip).DateTime));
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-17", null)]
    [InlineData("2026-09-17", "2026-12-17", null)]
    [InlineData("2026-09-16", "2026-12-17", "El periodo no puede tener más de 92 días.")]
    [InlineData("2026-12-10", "2026-12-09", "La fecha final no puede ser anterior a la inicial.")]
    [InlineData("2026-12-17", "2026-12-18", "La fecha final no puede ser posterior a hoy.")]
    public void TheReportQuery_AcceptsUpTo92DaysEndingTodayAtTheLatest(string from, string to, string? error)
    {
        var validator = new OperationsReportQueryValidator(new ManualTimeProvider(Now));

        var result = validator.Validate(new OperationsReportQuery(DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture)));

        Assert.Equal(error, result.Errors.SingleOrDefault()?.ErrorMessage);
        Assert.All(result.Errors, e => Assert.Equal("To", e.PropertyName));
    }

    [Fact]
    public void TheReportQuery_RejectsAnEmptyLine()
    {
        var validator = new OperationsReportQueryValidator(new ManualTimeProvider(Now));

        var exception = Assert.Throws<ValidationException>(() => validator.ValidateAndThrow(new OperationsReportQuery(Today, Today, Guid.Empty)));

        Assert.Equal("LineId", Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public void Assembling_FillsEveryDay_AddsTotals_AndOrdersBusesDriversAndBands()
    {
        var lineId = Guid.NewGuid();
        var bus2 = Guid.NewGuid();
        var bus12 = Guid.NewGuid();
        var ana = Guid.NewGuid();
        var beto = Guid.NewGuid();
        var bus31 = Guid.NewGuid();
        var alvaro = Guid.NewGuid();
        var data = new OperationsData(
            [
                new DayTrips(new DateOnly(2026, 12, 15), new TripCounts(3, 1, 0, 200.4, 18_250)),
                new DayTrips(new DateOnly(2026, 12, 17), new TripCounts(1, 0, 2, 100.2, 4_500)),
            ],
            new PeriodTrips(3, 2, 2, 52.34, null),
            [
                new BusTrips(bus12, "12", "P12", "105", ["Beto"], new TripCounts(2, 0, 1, 150, 9_000)),
                new BusTrips(bus2, "2", "P2", "105", ["Ana"], new TripCounts(2, 1, 1, 150.6, 13_750)),
            ],
            [
                new DriverTrips(beto, "Beto", ["12"], 1, new TripCounts(2, 0, 1, 150, 9_000)),
                new DriverTrips(ana, "Ana", ["2"], 2, new TripCounts(2, 1, 1, 150.6, 13_750)),
            ],
            [
                new HeadwayMedian(lineId, "105", Direction.Inbound, 1, 14.25, 3),
                new HeadwayMedian(lineId, "105", Direction.Outbound, 4, 20, 2),
                new HeadwayMedian(lineId, "105", Direction.Outbound, 1, 12.5, 2),
            ],
            13.04,
            [
                new AlertCount(new DateOnly(2026, 12, 15), AlertType.OffRoute, bus2, "2", "P2", "105", ana, "Ana", 2),
                new AlertCount(new DateOnly(2026, 12, 17), AlertType.NoSignal, bus12, "12", "P12", "105", beto, "Beto", 1),
                new AlertCount(new DateOnly(2026, 12, 16), AlertType.Stopped, bus31, "31", "P31", "105", alvaro, "Álvaro", 1),
            ]);

        var report = OperationsReportService.Assemble(new OperationsReportQuery(new DateOnly(2026, 12, 15), Today, lineId), "105", Now, data);

        Assert.Equal(
            [(new DateOnly(2026, 12, 15), 3, 1, 200, 18.3, 2), (new DateOnly(2026, 12, 16), 0, 0, 0, 0.0, 1), (Today, 1, 0, 100, 4.5, 1)],
            report.Days.Select(d => (d.Date, d.CompletedTrips, d.IncompleteTrips, d.ServiceMinutes, d.DistanceKm, d.Alerts)));
        var totals = report.Totals;
        Assert.Equal((4, 1, 2, 301, 22.8, 3, 2, 2), (
            totals.CompletedTrips, totals.IncompleteTrips, totals.UnmeasuredTrips, totals.ServiceMinutes, totals.DistanceKm,
            totals.Shifts, totals.Buses, totals.Drivers));
        Assert.Equal(new TripMinutesByDirection(52.3, null), totals.AvgTripMinutes);
        Assert.Equal(13.0, totals.MedianHeadwayMinutes);
        Assert.Equal((2, 1, 1), (totals.Alerts.OffRoute, totals.Alerts.Stopped, totals.Alerts.NoSignal));
        Assert.Equal(
            [(Direction.Outbound, "06-09", 12.5), (Direction.Outbound, "17-21", 20.0), (Direction.Inbound, "06-09", 14.3)],
            report.Headways.Select(h => (h.Direction, h.Band.Key, h.MedianMinutes)));
        Assert.Equal(
            [("2", 2, 13.8, 151, 2), ("12", 1, 9.0, 150, 2), ("31", 1, 0.0, 0, 0)],
            report.Buses.Select(b => (b.InternalNumber, b.Alerts, b.DistanceKm, b.ServiceMinutes, b.CompletedTrips)));
        Assert.Equal([("Álvaro", 1, 0), ("Ana", 2, 2), ("Beto", 1, 1)], report.Drivers.Select(d => (d.FullName, d.Alerts, d.Shifts)));
        Assert.Empty(report.Buses[2].Drivers);
        Assert.Equal(report.Buses.Sum(b => b.Alerts), totals.Alerts.OffRoute + totals.Alerts.Stopped + totals.Alerts.NoSignal);
        Assert.Equal(report.Drivers.Sum(d => d.Alerts), totals.Alerts.OffRoute + totals.Alerts.Stopped + totals.Alerts.NoSignal);
        Assert.Equal(("105", lineId, Now), (report.LineCode, report.LineId, report.GeneratedAt));
    }

    [Theory]
    [InlineData("105", "operacion_105_2026-12-01_2026-12-17.xlsx")]
    [InlineData("C/01 ñ", "operacion_C01_2026-12-01_2026-12-17.xlsx")]
    [InlineData("///", "operacion_linea_2026-12-01_2026-12-17.xlsx")]
    [InlineData(null, "operacion_todas_2026-12-01_2026-12-17.xlsx")]
    public void TheExportFileName_HasTheLineAndThePeriod(string? lineCode, string expected)
    {
        var report = OperationsReportService.Assemble(
            new OperationsReportQuery(new DateOnly(2026, 12, 1), Today),
            lineCode,
            Now,
            new OperationsData([], new PeriodTrips(0, 0, 0, null, null), [], [], [], null, []));

        Assert.Equal(expected, OperationsReportService.FileName(report));
    }
}
