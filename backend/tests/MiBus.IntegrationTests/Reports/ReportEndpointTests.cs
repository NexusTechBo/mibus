using System.Globalization;
using System.Net;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using MiBus.Application.Alerts;
using MiBus.Application.Common;
using MiBus.Application.Reports;
using MiBus.Domain;
using MiBus.Infrastructure.Reports;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Npgsql;

namespace MiBus.IntegrationTests.Reports;

public sealed class ReportEndpointTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheOperationsReport_CountsTripsByLaPazDay_HeadwaysByBand_AndTotalsByBusAndDriver()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var scenario = await CreateScenarioAsync(api.Clock);
        var operatorUser = await api.SignInAsAsync(client, scenario.Fleet.TenantId, "TenantOperator", _ct);
        var period = $"from={Iso(scenario.Day1)}&to={Iso(scenario.Day2)}";

        var report = await GetAsync<OperationsReportResponse>(client, operatorUser, $"/admin/reports/operations?{period}&lineId={scenario.Fleet.LineId}");
        var central = await GetAsync<OperationsReportResponse>(client, operatorUser, $"/admin/reports/operations?{period}");

        Assert.Equal((scenario.Fleet.LineId, (string?)scenario.LineCode), (report.LineId, report.LineCode));
        Assert.Equal(
            [(scenario.Day1, 6, 1, 350, 12.9, 1), (scenario.Day2, 1, 0, 95, 2.0, 2)],
            report.Days.Select(d => (d.Date, d.CompletedTrips, d.IncompleteTrips, d.ServiceMinutes, d.DistanceKm, d.Alerts)));
        var totals = report.Totals;
        Assert.Equal((7, 1, 1, 445, 14.9, 4, 2, 2), (
            totals.CompletedTrips, totals.IncompleteTrips, totals.UnmeasuredTrips, totals.ServiceMinutes, totals.DistanceKm,
            totals.Shifts, totals.Buses, totals.Drivers));
        Assert.Equal(new TripMinutesByDirection(50, 50), totals.AvgTripMinutes);
        Assert.Equal(12.5, totals.MedianHeadwayMinutes);
        Assert.Equal(new AlertTypeCounts(1, 1, 1), totals.Alerts);
        var headway = Assert.Single(report.Headways);
        Assert.Equal((scenario.LineCode, Direction.Outbound, "06-09", 12.5, 2), (headway.LineCode, headway.Direction, headway.Band.Key, headway.MedianMinutes, headway.Samples));
        Assert.Equal(
            [("7", 3, 1, 1, 2), ("12", 4, 0, 1, 2), ("45", 0, 0, 1, 0)],
            report.Buses.Select(b => (b.InternalNumber, b.CompletedTrips, b.IncompleteTrips, b.Alerts, b.Drivers.Count)));
        Assert.Equal([scenario.Ana, scenario.Beto], report.Buses[0].Drivers);
        Assert.Equal(
            [(scenario.Ana, 2, 3, 1, 2), (scenario.Beto, 2, 4, 0, 0), (scenario.Carla, 0, 0, 0, 1)],
            report.Drivers.Select(d => (d.FullName, d.Shifts, d.CompletedTrips, d.IncompleteTrips, d.Alerts)));
        Assert.Equal(["7", "12"], report.Drivers[0].Buses);
        Assert.Equal((8, 3), (central.Totals.CompletedTrips, central.Totals.Buses));
        Assert.Equal(report.Buses.Sum(b => b.Alerts), report.Drivers.Sum(d => d.Alerts));
        Assert.Equal(3, report.Buses.Sum(b => b.Alerts));
        Assert.Null(central.LineCode);
    }

    [Fact]
    public async Task TheExport_IsAnXlsxAttachment_WithTheReportSheets()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var scenario = await CreateScenarioAsync(api.Clock);
        var admin = await api.SignInAsAsync(client, scenario.Fleet.TenantId, "TenantAdmin", _ct);

        using var response = await client.GetAsAsync(
            $"/admin/reports/operations/export?from={Iso(scenario.Day1)}&to={Iso(scenario.Day2)}&lineId={scenario.Fleet.LineId}", admin, _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ReportFile.XlsxContentType, response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal($"operacion_{scenario.LineCode}_{Iso(scenario.Day1)}_{Iso(scenario.Day2)}.xlsx", response.Content.Headers.ContentDisposition.FileNameStar);
        await using var stream = new MemoryStream(await response.Content.ReadAsByteArrayAsync(_ct));
        using var workbook = SpreadsheetDocument.Open(stream, isEditable: false);
        var sheets = workbook.WorkbookPart!.Workbook!.Sheets!.Elements<Sheet>().ToList();
        Assert.Equal(
            [XlsxReportWriter.SummarySheet, XlsxReportWriter.DaysSheet, XlsxReportWriter.HeadwaysSheet, XlsxReportWriter.BusesSheet, XlsxReportWriter.DriversSheet],
            sheets.Select(s => s.Name!.Value));
        var buses = (WorksheetPart)workbook.WorkbookPart.GetPartById(sheets[3].Id!.Value!);
        Assert.Equal(4, buses.Worksheet!.GetFirstChild<SheetData>()!.Elements<Row>().Count());
    }

    [Fact]
    public async Task InvalidPeriods_AreRejected_AndALineOfAnotherCentralIsNotFound()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var foreign = await database.CreateFleetAsync(_ct);
        var operatorUser = await api.SignInAsAsync(client, fleet.TenantId, "TenantOperator", _ct);
        var today = BoliviaTime.Today(api.Clock);

        using var tooLong = await client.GetAsAsync($"/admin/reports/operations?from={Iso(today.AddDays(-92))}&to={Iso(today)}", operatorUser, _ct);
        using var future = await client.GetAsAsync($"/admin/reports/operations?from={Iso(today)}&to={Iso(today.AddDays(1))}", operatorUser, _ct);
        using var inverted = await client.GetAsAsync(
            $"/admin/reports/operations/export?from={Iso(today)}&to={Iso(today.AddDays(-1))}", operatorUser, _ct);
        using var missing = await client.GetAsAsync($"/admin/reports/operations?to={Iso(today)}", operatorUser, _ct);
        using var foreignLine = await client.GetAsAsync(
            $"/admin/reports/operations?from={Iso(today)}&to={Iso(today)}&lineId={foreign.LineId}", operatorUser, _ct);
        using var foreignExport = await client.GetAsAsync(
            $"/admin/reports/operations/export?from={Iso(today)}&to={Iso(today)}&lineId={foreign.LineId}", operatorUser, _ct);
        using var emptyLine = await client.GetAsAsync($"/admin/reports/today?lineId={Guid.Empty}", operatorUser, _ct);
        using var foreignToday = await client.GetAsAsync($"/admin/reports/today?lineId={foreign.LineId}", operatorUser, _ct);
        using var unknownToday = await client.GetAsAsync($"/admin/reports/today?lineId={Guid.NewGuid()}", operatorUser, _ct);
        var longest = await GetAsync<OperationsReportResponse>(
            client, operatorUser, $"/admin/reports/operations?from={Iso(today.AddDays(-91))}&to={Iso(today)}");

        Assert.Equal("El periodo no puede tener más de 92 días.", (await tooLong.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").GetProperty("to")[0].GetString());
        Assert.Equal("La fecha final no puede ser posterior a hoy.", (await future.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").GetProperty("to")[0].GetString());
        Assert.True((await inverted.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("to", out _));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(
            (HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            (foreignLine.StatusCode, foreignExport.StatusCode, foreignToday.StatusCode, unknownToday.StatusCode));
        Assert.True((await emptyLine.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("lineId", out _));
        Assert.Equal(92, longest.Days.Count);
        Assert.Equal(0, longest.Totals.CompletedTrips);
    }

    [Fact]
    public async Task AnotherCentral_SeesNoneOfTheTrips()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var scenario = await CreateScenarioAsync(api.Clock);
        var foreign = await database.CreateFleetAsync(_ct);
        var stranger = await api.SignInAsAsync(client, foreign.TenantId, "TenantAdmin", _ct);

        var report = await GetAsync<OperationsReportResponse>(
            client, stranger, $"/admin/reports/operations?from={Iso(scenario.Day1)}&to={Iso(scenario.Day2)}");
        var today = await GetAsync<TodayReportResponse>(client, stranger, "/admin/reports/today");

        Assert.Equal((0, 0, 0), (report.Totals.CompletedTrips, report.Totals.Buses, report.Totals.Alerts.OffRoute));
        Assert.Empty(report.Buses);
        Assert.Empty(today.ByBus);
    }

    [Fact]
    public async Task TodaysTrips_AreCountedPerBus_WithThePendingOnes()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var otherLine = await database.CreateLineAsync(_ct, fleet.TenantId);
        var busA = await database.AddBusAsync(fleet, _ct, internalNumber: "5");
        var busB = await database.AddBusAsync(fleet, _ct, internalNumber: "6", lineId: otherLine.LineId);
        var driver = (await database.AddDriverAsync(fleet.TenantId, _ct)).Id;
        var today = BoliviaTime.Today(api.Clock);
        var start = BoliviaTime.StartOfDay(today);
        var yesterday = await InsertShiftAsync(fleet.TenantId, fleet.LineId, busA, driver, start.AddHours(-3), start.AddHours(-1));
        await InsertTripAsync(fleet, yesterday, 1, Direction.Outbound, start.AddHours(-3), 50, Measured(2000));
        var shiftA = await InsertShiftAsync(fleet.TenantId, fleet.LineId, busA, driver, start.AddMinutes(1), start.AddMinutes(10));
        await InsertTripAsync(fleet, shiftA, 1, Direction.Outbound, start.AddMinutes(1), 2, Measured(2000));
        await InsertTripAsync(fleet, shiftA, 2, Direction.Inbound, start.AddMinutes(4), 2, Measured(600, complete: false));
        await InsertTripAsync(fleet, shiftA, 3, Direction.Outbound, start.AddMinutes(7), 2, TripData.Unmeasured);
        var shiftB = await InsertShiftAsync(fleet.TenantId, otherLine.LineId, busB, driver, start.AddMinutes(11), start.AddMinutes(20));
        await InsertTripAsync(fleet, shiftB, 1, Direction.Outbound, start.AddMinutes(11), 2, Measured(1900));
        var operatorUser = await api.SignInAsAsync(client, fleet.TenantId, "TenantOperator", _ct);

        using var first = await client.GetAsAsync("/admin/reports/today", operatorUser, _ct);
        var all = await first.ExpectAsync<TodayReportResponse>(HttpStatusCode.OK, _ct);
        var line = await GetAsync<TodayReportResponse>(client, operatorUser, $"/admin/reports/today?lineId={fleet.LineId}");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin/reports/today");
        request.Headers.TryAddWithoutValidation("If-None-Match", first.Headers.ETag!.ToString());
        operatorUser.Cookies.Apply(request);
        using var notModified = await client.SendAsync(request, _ct);

        Assert.Equal((today, 2, 1, 1), (all.Date, all.CompletedTrips, all.IncompleteTrips, all.PendingTrips));
        Assert.Equal(
            [(busA, 1, 1, 1), (busB, 1, 0, 0)],
            all.ByBus.OrderBy(b => b.BusId == busA ? 0 : 1).Select(b => (b.BusId, b.CompletedTrips, b.IncompleteTrips, b.PendingTrips)));
        Assert.Equal((1, 1, 1), (line.CompletedTrips, line.IncompleteTrips, line.PendingTrips));
        Assert.Equal(busA, Assert.Single(line.ByBus).BusId);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
    }

    [Fact]
    public async Task TheReportQueries_UnderRls_ReadTripsAndAlertsThroughTheirTenantIndexes()
    {
        var fleet = await database.CreateFleetAsync(_ct);
        var bus = await database.AddBusAsync(fleet, _ct);
        var driver = (await database.AddDriverAsync(fleet.TenantId, _ct)).Id;
        var origin = DateTimeOffset.UtcNow.AddDays(-400);
        var shift = await InsertShiftAsync(fleet.TenantId, fleet.LineId, bus, driver, origin, origin.AddDays(400));
        await using (var ballast = database.Admin.CreateCommand("""
            INSERT INTO trips (id, tenant_id, shift_id, sequence, direction, route_id, started_at, ended_at, distance_m, covered_m,
                completed, mid_crossed_at, measured_at, created_at, updated_at)
            SELECT gen_random_uuid(), @tenant, @shift, g, CASE WHEN g % 2 = 0 THEN 'Inbound' ELSE 'Outbound' END, @route,
                @origin + g * interval '2 hours', @origin + g * interval '2 hours' + interval '50 minutes', 2000, 1900, true,
                @origin + g * interval '2 hours' + interval '25 minutes', now(), now(), now()
            FROM generate_series(1, 4000) AS g;
            INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, type, started_at, opened_at, closed_at, close_reason,
                created_at, updated_at)
            SELECT gen_random_uuid(), @tenant, @line, @bus, @driver, @shift, 'Stopped', @origin + g * interval '2 hours',
                @origin + g * interval '2 hours', @origin + g * interval '2 hours' + interval '5 minutes', 'Resolved', now(), now()
            FROM generate_series(1, 4000) AS g;
            """))
        {
            ballast.Parameters.AddWithValue("tenant", fleet.TenantId);
            ballast.Parameters.AddWithValue("shift", shift);
            ballast.Parameters.AddWithValue("route", fleet.OutboundRouteId);
            ballast.Parameters.AddWithValue("line", fleet.LineId);
            ballast.Parameters.AddWithValue("bus", bus);
            ballast.Parameters.AddWithValue("driver", driver);
            ballast.Parameters.AddWithValue("origin", origin);
            await ballast.ExecuteNonQueryAsync(_ct);
        }

        await database.AnalyzeAsync(_ct, "trips", "shifts", "alerts");
        var from = DateTimeOffset.UtcNow.AddDays(-7);
        var window = new OperationsWindow(from, from.AddDays(7), null, DateTimeOffset.UtcNow, BoliviaTime.ZoneId, HeadwayBands.All, HeadwayBands.MaxHeadway);
        string[] tripIndexes = ["ix_trips_tenant_id_started_at", "ix_trips_tenant_id_route_id_started_at"];
        foreach (var (sql, table, indexes) in new[]
        {
            (OperationsReportQueries.SummarySql, "trips", tripIndexes),
            (OperationsReportQueries.HeadwaysSql, "trips", tripIndexes),
            (OperationsReportQueries.AlertsSql, "alerts", ["ix_alerts_tenant_id_opened_at"]),
        })
        {
            await using var connection = await database.OpenAppConnectionAsync(fleet.TenantId, _ct);
            await using var explain = new NpgsqlCommand(sql, connection);
            OperationsReportQueries.AddParameters(explain, window);

            var plan = await QueryPlans.ExplainAsync(explain, _ct, QueryPlans.NoSeqScan);

            QueryPlans.AssertIndexAccess(plan, table, indexes);
            Assert.Matches(table == "trips" ? "Index Cond: .*started_at >=" : "Index Cond: .*opened_at >=", plan);
        }
    }

    private async Task<ReportScenario> CreateScenarioAsync(TimeProvider clock)
    {
        var fleet = await database.CreateFleetAsync(_ct);
        var lineCode = await database.AdminScalarAsync<string>("SELECT code FROM lines WHERE id = @id", fleet.LineId, _ct);
        var bus7 = await database.AddBusAsync(fleet, _ct, internalNumber: "7");
        var bus12 = await database.AddBusAsync(fleet, _ct, internalNumber: "12");
        var ana = (await database.AddDriverAsync(fleet.TenantId, _ct)).Id;
        var beto = (await database.AddDriverAsync(fleet.TenantId, _ct)).Id;
        var suffix = TestData.Unique(5);
        var anaName = "Ana Reporte " + suffix;
        var betoName = "Beto Reporte " + suffix;
        await RenameDriverAsync(ana, anaName);
        await RenameDriverAsync(beto, betoName);
        var today = BoliviaTime.Today(clock);
        var day1 = today.AddDays(-2);
        var day2 = today.AddDays(-1);
        DateTimeOffset At(DateOnly date, int hour, int minute) => BoliviaTime.At(date, new TimeOnly(hour, minute));

        var shiftA = await InsertShiftAsync(fleet.TenantId, fleet.LineId, bus7, ana, At(day1, 6, 0), At(day1, 8, 40));
        await InsertTripAsync(fleet, shiftA, 1, Direction.Outbound, At(day1, 6, 0), 50, Measured(2000, At(day1, 6, 25)));
        await InsertTripAsync(fleet, shiftA, 2, Direction.Inbound, At(day1, 6, 55), 50, Measured(900, null, complete: false));
        await InsertTripAsync(fleet, shiftA, 3, Direction.Outbound, At(day1, 7, 50), 50, Measured(2000, At(day1, 8, 14)));
        await InsertAlertAsync(fleet.TenantId, fleet.LineId, bus7, ana, shiftA, "OffRoute", At(day1, 7, 0));

        var shiftB = await InsertShiftAsync(fleet.TenantId, fleet.LineId, bus12, beto, At(day1, 6, 10), At(day1, 8, 50));
        await InsertTripAsync(fleet, shiftB, 1, Direction.Outbound, At(day1, 6, 10), 50, Measured(2000, At(day1, 6, 35)));
        await InsertTripAsync(fleet, shiftB, 2, Direction.Inbound, At(day1, 7, 5), 50, Measured(2000, At(day1, 7, 30)));
        await InsertTripAsync(fleet, shiftB, 3, Direction.Outbound, At(day1, 8, 0), 50, Measured(2000, At(day1, 8, 29)));

        var shiftC = await InsertShiftAsync(fleet.TenantId, fleet.LineId, bus7, beto, At(day1, 23, 30), At(day2, 0, 20));
        await InsertTripAsync(fleet, shiftC, 1, Direction.Outbound, At(day1, 23, 30), 50, Measured(2000, At(day1, 23, 55)));

        var shiftE = await InsertShiftAsync(fleet.TenantId, fleet.LineId, bus12, ana, At(day2, 10, 0), At(day2, 11, 40));
        await InsertTripAsync(fleet, shiftE, 1, Direction.Outbound, At(day2, 10, 0), 50, Measured(2000, At(day2, 10, 24)));
        await InsertTripAsync(fleet, shiftE, 2, Direction.Inbound, At(day2, 10, 55), 45, TripData.Unmeasured);
        await InsertAlertAsync(fleet.TenantId, fleet.LineId, bus12, ana, shiftE, "NoSignal", At(day2, 11, 0));

        var bus45 = await database.AddBusAsync(fleet, _ct, internalNumber: "45");
        var carla = (await database.AddDriverAsync(fleet.TenantId, _ct)).Id;
        var carlaName = "Carla Reporte " + suffix;
        await RenameDriverAsync(carla, carlaName);
        var shiftD = await InsertShiftAsync(fleet.TenantId, fleet.LineId, bus45, carla, At(day2, 5, 0), At(day2, 5, 40));
        await InsertAlertAsync(fleet.TenantId, fleet.LineId, bus45, carla, shiftD, "Stopped", At(day2, 5, 20));

        var otherLine = await database.CreateFleetAsync(_ct, fleet.TenantId);
        var otherBus = await database.AddBusAsync(otherLine, _ct, internalNumber: "90");
        var shiftOther = await InsertShiftAsync(fleet.TenantId, otherLine.LineId, otherBus, beto, At(day2, 15, 0), At(day2, 16, 0));
        await InsertTripAsync(otherLine, shiftOther, 1, Direction.Outbound, At(day2, 15, 0), 50, Measured(2000, At(day2, 15, 25)));

        return new ReportScenario(fleet, lineCode!, day1, day2, anaName, betoName, carlaName);
    }

    private static TripData Measured(int distanceM, DateTimeOffset? midCrossedAt = null, bool complete = true) =>
        new(distanceM, complete ? 1900 : 700, complete, midCrossedAt, true);

    private async Task RenameDriverAsync(Guid id, string name)
    {
        await using var command = database.Admin.CreateCommand("UPDATE drivers SET full_name = @name WHERE id = @id");
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("name", name);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task<Guid> InsertShiftAsync(Guid tenantId, Guid lineId, Guid busId, Guid driverId, DateTimeOffset startedAt, DateTimeOffset endedAt)
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO shifts (id, tenant_id, line_id, bus_id, driver_id, started_at, ended_at, status, created_at, updated_at)
            VALUES (@id, @tenant, @line, @bus, @driver, @started, @ended, 'Ended', now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("line", lineId);
        command.Parameters.AddWithValue("bus", busId);
        command.Parameters.AddWithValue("driver", driverId);
        command.Parameters.AddWithValue("started", startedAt);
        command.Parameters.AddWithValue("ended", endedAt);
        await command.ExecuteNonQueryAsync(_ct);
        return id;
    }

    private async Task InsertTripAsync(TrackingFleet fleet, Guid shiftId, int sequence, Direction direction, DateTimeOffset startedAt, int minutes, TripData data)
    {
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO trips (id, tenant_id, shift_id, sequence, direction, route_id, started_at, ended_at, distance_m, covered_m,
                completed, mid_crossed_at, measured_at, created_at, updated_at)
            VALUES (@id, @tenant, @shift, @sequence, @direction, @route, @started, @ended, @distance, @covered, @completed, @mid,
                CASE WHEN @measured THEN @ended + interval '35 minutes' END, now(), now())
            """);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenant", fleet.TenantId);
        command.Parameters.AddWithValue("shift", shiftId);
        command.Parameters.AddWithValue("sequence", sequence);
        command.Parameters.AddWithValue("direction", direction.ToString());
        command.Parameters.AddWithValue("route", direction == Direction.Outbound ? fleet.OutboundRouteId : fleet.InboundRouteId);
        command.Parameters.AddWithValue("started", startedAt);
        command.Parameters.AddWithValue("ended", startedAt.AddMinutes(minutes));
        command.Parameters.AddWithValue("distance", data.Measured ? data.DistanceM : DBNull.Value);
        command.Parameters.AddWithValue("covered", data.Measured ? data.CoveredM : DBNull.Value);
        command.Parameters.AddWithValue("completed", data.Measured ? data.Completed : DBNull.Value);
        command.Parameters.AddWithValue("mid", (object?)data.MidCrossedAt ?? DBNull.Value);
        command.Parameters.AddWithValue("measured", data.Measured);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task InsertAlertAsync(Guid tenantId, Guid lineId, Guid busId, Guid driverId, Guid shiftId, string type, DateTimeOffset openedAt)
    {
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, type, started_at, opened_at, closed_at, close_reason,
                created_at, updated_at)
            VALUES (@id, @tenant, @line, @bus, @driver, @shift, @type, @opened - interval '3 minutes', @opened,
                @opened + interval '5 minutes', 'Resolved', now(), now())
            """);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("line", lineId);
        command.Parameters.AddWithValue("bus", busId);
        command.Parameters.AddWithValue("driver", driverId);
        command.Parameters.AddWithValue("shift", shiftId);
        command.Parameters.AddWithValue("type", type);
        command.Parameters.AddWithValue("opened", openedAt);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task<T> GetAsync<T>(HttpClient client, SignedInUser user, string path)
    {
        using var response = await client.GetAsAsync(path, user, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record ReportScenario(TrackingFleet Fleet, string LineCode, DateOnly Day1, DateOnly Day2, string Ana, string Beto, string Carla);

    private sealed record TripData(int DistanceM, int CoveredM, bool Completed, DateTimeOffset? MidCrossedAt, bool Measured)
    {
        public static TripData Unmeasured { get; } = new(0, 0, false, null, false);
    }
}
