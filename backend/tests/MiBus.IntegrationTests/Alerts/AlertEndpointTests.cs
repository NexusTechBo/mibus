using System.Net;
using System.Net.Http.Json;
using MiBus.Application.Alerts;
using MiBus.Application.Common;
using MiBus.Domain.Alerts;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Alerts;

public sealed class AlertEndpointTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Operator_ListsFiltersAndAcknowledgesAlerts_OnlyOnce_AndItIsAudited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var now = api.Clock.Now;
        var offRoute = await InsertAlertAsync(driving, "OffRoute", now.AddMinutes(-1), closed: false);
        var noSignal = await InsertAlertAsync(driving, "NoSignal", now.AddMinutes(-30), closed: true);
        var emptyLine = await database.CreateLineAsync(_ct, driving.Fleet.TenantId);
        var operatorUser = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);
        var admin = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantAdmin", _ct);
        var operatorName = await database.AdminScalarAsync<string>("SELECT full_name FROM users WHERE id = @id", operatorUser.User.Id, _ct);

        var all = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, "/admin/alerts");
        var open = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, "/admin/alerts?status=Open");
        var byType = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, "/admin/alerts?type=NoSignal");
        var byBus = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, $"/admin/alerts?busId={driving.BusId}&lineId={driving.Fleet.LineId}");
        var recent = await GetAsync<PagedResult<AlertResponse>>(
            client, operatorUser, $"/admin/alerts?from={Uri.EscapeDataString(now.AddMinutes(-5).ToString("O"))}");
        var summary = await GetAsync<AlertSummaryResponse>(client, operatorUser, "/admin/alerts/summary");
        var older = await GetAsync<PagedResult<AlertResponse>>(
            client, operatorUser, $"/admin/alerts?to={Uri.EscapeDataString(now.AddMinutes(-5).ToString("O"))}");
        var byNumber = await GetAsync<PagedResult<AlertResponse>>(
            client, operatorUser, $"/admin/alerts?q={Uri.EscapeDataString(all.Items[0].InternalNumber.ToLowerInvariant())}");
        var byDriverName = await GetAsync<PagedResult<AlertResponse>>(
            client, operatorUser, $"/admin/alerts?q={Uri.EscapeDataString(all.Items[0].Driver.FullName)}");
        var noMatch = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, "/admin/alerts?q=zzzz-sin-coincidencias");
        var ownLine = await GetAsync<AlertSummaryResponse>(client, operatorUser, $"/admin/alerts/summary?lineId={driving.Fleet.LineId}");
        var otherLine = await GetAsync<AlertSummaryResponse>(client, operatorUser, $"/admin/alerts/summary?lineId={emptyLine.LineId}");

        var acknowledged = await PostAsync<AlertResponse>(client, operatorUser, $"/admin/alerts/{offRoute}/acknowledge", new { note = "  Llamé al chofer  " });
        using var again = await client.PostAsAsync($"/admin/alerts/{offRoute}/acknowledge", admin, _ct, new { note = "Yo también" });
        var closedAcknowledged = await PostAsync<AlertResponse>(client, admin, $"/admin/alerts/{noSignal}/acknowledge", new { });
        var pending = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, "/admin/alerts?acknowledged=false");
        var attended = await GetAsync<PagedResult<AlertResponse>>(client, operatorUser, "/admin/alerts?acknowledged=true&type=OffRoute");
        var detail = await GetAsync<AlertResponse>(client, operatorUser, $"/admin/alerts/{offRoute}");
        var afterSummary = await GetAsync<AlertSummaryResponse>(client, operatorUser, "/admin/alerts/summary");

        Assert.Equal([offRoute, noSignal], all.Items.Select(a => a.Id));
        Assert.Equal(offRoute, Assert.Single(open.Items).Id);
        Assert.Equal(noSignal, Assert.Single(byType.Items).Id);
        Assert.Equal(2, byBus.Items.Count);
        Assert.Equal(offRoute, Assert.Single(recent.Items).Id);
        Assert.Equal(new AlertSummaryResponse(1, 1, new AlertTypeCounts(1, 0, 0)), summary);
        Assert.Equal((AlertStatus.Open, driving.Driver.Id, driving.Shift.Id), (all.Items[0].Status, all.Items[0].Driver.Id, all.Items[0].ShiftId));
        Assert.Equal((AlertStatus.Closed, (AlertCloseReason?)AlertCloseReason.Resolved), (all.Items[1].Status, all.Items[1].CloseReason));
        Assert.Equal(("Llamé al chofer", operatorName), (acknowledged.Note, acknowledged.AcknowledgedByName));
        Assert.NotNull(acknowledged.AcknowledgedAt);
        Assert.Equal(AlertStatus.Open, acknowledged.Status);
        var conflict = await again.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("conflict", conflict.GetProperty("type").GetString());
        Assert.Equal($"Ya la atendió {operatorName}.", conflict.GetProperty("detail").GetString());
        Assert.Equal(("Llamé al chofer", operatorName), (detail.Note, detail.AcknowledgedByName));
        Assert.Equal((AlertStatus.Closed, (string?)null), (closedAcknowledged.Status, closedAcknowledged.Note));
        Assert.Empty(pending.Items);
        Assert.Equal(offRoute, Assert.Single(attended.Items).Id);
        Assert.Equal(noSignal, Assert.Single(older.Items).Id);
        Assert.Equal(2, byNumber.Items.Count);
        Assert.Equal(2, byDriverName.Items.Count);
        Assert.Empty(noMatch.Items);
        Assert.Equal(summary, ownLine);
        Assert.Equal(new AlertSummaryResponse(0, 0, new AlertTypeCounts(0, 0, 0)), otherLine);
        Assert.Equal(new AlertSummaryResponse(1, 0, new AlertTypeCounts(1, 0, 0)), afterSummary);
        Assert.Equal(["alert.acknowledged"], (await database.AuditAsync(offRoute, _ct)).Select(row => row.Action));
    }

    [Fact]
    public async Task AlertsOfAnotherCentral_AreNotFound()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var alert = await InsertAlertAsync(driving, "Stopped", api.Clock.Now, closed: false);
        var foreign = await database.CreateFleetAsync(_ct);
        var stranger = await api.SignInAsAsync(client, foreign.TenantId, "TenantAdmin", _ct);

        using var get = await client.GetAsAsync($"/admin/alerts/{alert}", stranger, _ct);
        using var acknowledge = await client.PostAsAsync($"/admin/alerts/{alert}/acknowledge", stranger, _ct, new { });
        var list = await GetAsync<PagedResult<AlertResponse>>(client, stranger, "/admin/alerts");

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (get.StatusCode, acknowledge.StatusCode));
        Assert.Empty(list.Items);
        Assert.Null(await database.AdminScalarAsync<DateTimeOffset?>("SELECT acknowledged_at FROM alerts WHERE id = @id", alert, _ct));
    }

    [Fact]
    public async Task TheListAndSummary_AnswerNotModified_UntilSomethingChanges()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var alert = await InsertAlertAsync(driving, "OffRoute", api.Clock.Now, closed: false);
        var operatorUser = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);

        using var first = await SendAsync(client, operatorUser, "/admin/alerts?status=Open", null);
        using var summary = await SendAsync(client, operatorUser, "/admin/alerts/summary", null);
        using var notModified = await SendAsync(client, operatorUser, "/admin/alerts?status=Open", first.Headers.ETag!.ToString());
        using var summaryNotModified = await SendAsync(client, operatorUser, "/admin/alerts/summary", summary.Headers.ETag!.ToString());
        using (await client.PostAsAsync($"/admin/alerts/{alert}/acknowledge", operatorUser, _ct, new { }))
        {
        }

        using var changed = await SendAsync(client, operatorUser, "/admin/alerts?status=Open", first.Headers.ETag!.ToString());
        using var summaryChanged = await SendAsync(client, operatorUser, "/admin/alerts/summary", summary.Headers.ETag!.ToString());

        Assert.True(first.Headers.ETag!.IsWeak);
        Assert.Equal((true, true), (first.Headers.CacheControl!.Private, first.Headers.CacheControl.NoCache));
        Assert.Equal((HttpStatusCode.NotModified, HttpStatusCode.NotModified), (notModified.StatusCode, summaryNotModified.StatusCode));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (changed.StatusCode, summaryChanged.StatusCode));
        Assert.NotEqual(first.Headers.ETag, changed.Headers.ETag);
    }

    [Fact]
    public async Task DatesWithoutTimeZone_AndAnInvertedRange_AreRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var operatorUser = await api.SignInAsAsync(client, fleet.TenantId, "TenantOperator", _ct);

        using var noOffset = await client.GetAsAsync("/admin/alerts?from=2026-12-15T08:00:00", operatorUser, _ct);
        using var inverted = await client.GetAsAsync(
            "/admin/alerts?from=2026-12-15T12:00:00Z&to=2026-12-15T11:00:00Z", operatorUser, _ct);

        Assert.Equal(AlertListQueryValidator.MissingOffsetMessage, (await noOffset.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").GetProperty("from")[0].GetString());
        Assert.True((await inverted.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("to", out _));
    }

    [Fact]
    public async Task Settings_StartWithTheDefaults_OnlyTheAdminChangesThem_WithVersionChecks()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var admin = await api.SignInAsAsync(client, fleet.TenantId, "TenantAdmin", _ct);
        var otherAdmin = await api.SignInAsAsync(client, fleet.TenantId, "TenantAdmin", _ct);
        var operatorUser = await api.SignInAsAsync(client, fleet.TenantId, "TenantOperator", _ct);
        var changes = new
        {
            offRouteEnabled = true,
            offRouteM = 400,
            offRouteMinutes = 5,
            stoppedEnabled = false,
            stoppedMinutes = 15,
            terminalRadiusM = 500,
            noSignalEnabled = true,
            noSignalMinutes = 3,
            version = 0u,
        };

        var defaults = await GetAsync<AlertSettingsResponse>(client, operatorUser, "/admin/alert-settings");
        using var forbidden = await client.PutAsAsync("/admin/alert-settings", operatorUser, _ct, changes);
        using var invalid = await client.PutAsAsync("/admin/alert-settings", admin, _ct, changes with { offRouteM = 50 });
        var saved = await (await client.PutAsAsync("/admin/alert-settings", admin, _ct, changes)).ExpectAsync<AlertSettingsResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync("/admin/alert-settings", otherAdmin, _ct, changes with { offRouteM = 900 });
        var current = await GetAsync<AlertSettingsResponse>(client, operatorUser, "/admin/alert-settings");
        var unchanged = await (await client.PutAsAsync("/admin/alert-settings", admin, _ct, changes with { version = saved.Version }))
            .ExpectAsync<AlertSettingsResponse>(HttpStatusCode.OK, _ct);

        Assert.Equal(new AlertSettingsResponse(true, 300, 3, true, 10, 300, true, 2, 0), defaults);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.True((await invalid.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("offRouteM", out _));
        Assert.Equal((400, 5, false, 15, 500, 3), (saved.OffRouteM, saved.OffRouteMinutes, saved.StoppedEnabled, saved.StoppedMinutes, saved.TerminalRadiusM, saved.NoSignalMinutes));
        Assert.NotEqual(0u, saved.Version);
        Assert.Equal("concurrency-conflict", (await stale.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(saved, current);
        Assert.Equal(saved, unchanged);
        var settingsId = await database.AdminScalarAsync<Guid>("SELECT id FROM alert_settings WHERE tenant_id = @id", fleet.TenantId, _ct);
        Assert.Equal(["alert_settings.updated"], (await database.AuditAsync(settingsId, _ct)).Select(row => row.Action));
    }

    private async Task<Guid> InsertAlertAsync(OnShift driving, string type, DateTimeOffset openedAt, bool closed)
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, trip_id, direction, type, started_at, opened_at,
                closed_at, close_reason, peak_off_route_m, landmark_name, geom, created_at, updated_at)
            VALUES (@id, @tenant, @line, @bus, @driver, @shift, @trip, 'Outbound', @type, @opened - interval '3 minutes', @opened,
                CASE WHEN @closed THEN @opened + interval '2 minutes' END, CASE WHEN @closed THEN 'Resolved' END,
                CASE WHEN @type = 'OffRoute' THEN 450 END, 'Plaza Colón', ST_SetSRID(ST_MakePoint(-66.157, -17.393), 4326), now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", driving.Fleet.TenantId);
        command.Parameters.AddWithValue("line", driving.Fleet.LineId);
        command.Parameters.AddWithValue("bus", driving.BusId);
        command.Parameters.AddWithValue("driver", driving.Driver.Id);
        command.Parameters.AddWithValue("shift", driving.Shift.Id);
        command.Parameters.AddWithValue("trip", driving.Shift.CurrentTrip!.Id);
        command.Parameters.AddWithValue("type", type);
        command.Parameters.AddWithValue("opened", openedAt);
        command.Parameters.AddWithValue("closed", closed);
        await command.ExecuteNonQueryAsync(_ct);
        return id;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, SignedInUser user, string path, string? etag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", etag);
        }

        user.Cookies.Apply(request);
        return await client.SendAsync(request, _ct);
    }

    private async Task<T> GetAsync<T>(HttpClient client, SignedInUser user, string path)
    {
        using var response = await client.GetAsAsync(path, user, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<T> PostAsync<T>(HttpClient client, SignedInUser user, string path, object body)
    {
        using var response = await client.PostAsAsync(path, user, _ct, body);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }
}
