using System.Net;
using System.Text.RegularExpressions;
using MiBus.Application.Common;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.EntityFrameworkCore;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Shifts;

public sealed class RouteEndsTests(PostgresFixture database) : IAsyncDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Microsoft.Extensions.DependencyInjection.ServiceProvider _services = database.CreateServices();

    [Fact]
    public async Task ShiftAndBusResponses_IncludeTheFirstAndLastLandmarkOfEachPublishedRoute()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await LandmarkedFleetAsync();
        RouteEndResponse[] expected =
        [
            new(Direction.Outbound, "Cala Cala", "La Cancha"),
            new(Direction.Inbound, null, null),
        ];

        var driving = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var got = await GetAsync<DriverShiftResponse>(client, $"/driver/shifts/{driving.Shift.Id}", driving.Token);
        var assignment = await GetAsync<DriverAssignmentResponse>(client, "/driver/me/assignment", driving.Token);
        var buses = await GetAsync<PagedResult<DriverBusOptionResponse>>(client, "/driver/buses", driving.Token);
        var switched = await PostAsync<DriverShiftResponse>(
            client, $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" });
        var ended = await PostAsync<DriverShiftResponse>(client, $"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null);
        var suggested = await GetAsync<DriverAssignmentResponse>(client, "/driver/me/assignment", driving.Token);

        Assert.Equal(expected, driving.Shift.RouteEnds);
        Assert.Equal(expected, got.RouteEnds);
        Assert.Equal(expected, assignment.ActiveShift!.RouteEnds);
        Assert.Equal(expected, assignment.SuggestedBus!.RouteEnds);
        Assert.Equal(expected, Assert.Single(buses.Items, bus => bus.Id == driving.BusId).RouteEnds);
        Assert.Equal(expected, switched.RouteEnds);
        Assert.Equal(expected, ended.RouteEnds);
        Assert.Null(suggested.ActiveShift);
        Assert.Equal(expected, suggested.SuggestedBus!.RouteEnds);
    }

    [Fact]
    public async Task ADirectionWithoutPublishedRoute_HasNoEntry()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct, withInbound: false);
        var land = RouteTestData.PointWkt(RouteLongitude, RouteLatitude);
        await database.InsertRouteAsync(
            fleet.Line, "Inbound", "Draft", 1, RouteTestData.Wkt(RouteTestData.NorthwardLine(RouteLongitude, RouteLatitude, 500)), _ct,
            ("Borrador", land));

        var driving = await api.StartDrivingAsync(client, _ct, fleet: fleet);

        Assert.Equal([new RouteEndResponse(Direction.Outbound, null, null)], driving.Shift.RouteEnds);
    }

    [Fact]
    public async Task TheQuery_ReturnsOnlyRoutesOfTheCurrentCentral()
    {
        var own = await LandmarkedFleetAsync();
        var foreign = await LandmarkedFleetAsync();
        await using var scope = _services.CreateTenantScope(own.TenantId);

        var rows = await RouteEndQueries.PublishedRouteEnds(scope.AppDb(), [own.LineId, foreign.LineId]).ToListAsync(_ct);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(own.LineId, row.LineId));
        Assert.Contains(new RouteEndRow(own.LineId, Direction.Outbound, "Cala Cala", "La Cancha"), rows);
    }

    [Fact]
    public async Task TheQuery_UnderRls_UsesThePublishedRouteAndLandmarkIndexes()
    {
        var fleet = await LandmarkedFleetAsync();
        await using var scope = _services.CreateTenantScope(fleet.TenantId);
        var db = scope.AppDb();
        await db.Database.OpenConnectionAsync(_ct);
        await db.Database.ExecuteSqlRawAsync("SET enable_seqscan = off", _ct);
        await using var command = RouteEndQueries.PublishedRouteEnds(db, [fleet.LineId, Guid.NewGuid()]).CreateDbCommand();
        command.CommandText = "EXPLAIN (COSTS OFF) " + command.CommandText;

        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                plan.Add(reader.GetString(0));
            }
        }

        var text = string.Join('\n', plan);
        Assert.True(Regex.IsMatch(text, @"Bitmap Index Scan on (ix|ak)_routes_\w+|Index (Only )?Scan( Backward)? using (ix|ak)_routes_\w+ on routes"), text);
        Assert.True(text.Contains("line_id = ANY", StringComparison.Ordinal), text);
        Assert.True(text.Contains("ix_route_landmarks_route_id_progress_m", StringComparison.Ordinal), text);
        Assert.False(text.Contains("Seq Scan", StringComparison.Ordinal), text);
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private async Task<TrackingFleet> LandmarkedFleetAsync()
    {
        var line = await database.CreateLineAsync(_ct);
        var path = RouteTestData.NorthwardLine(RouteLongitude, RouteLatitude, 2000);
        var start = RouteTestData.PointWkt(RouteLongitude, RouteLatitude);
        await database.InsertRouteWithLandmarksAsync(
            line, "Outbound", "Archived", 1, RouteTestData.Wkt(path), [("Antigua salida", start, 0), ("Antigua llegada", start, 2000)], _ct);
        var outbound = await database.InsertRouteWithLandmarksAsync(
            line,
            "Outbound",
            "Published",
            2,
            RouteTestData.Wkt(path),
            [("La Cancha", start, 2000), ("Plaza Colón", start, 900), ("Cala Cala", start, 0)],
            _ct);
        var back = RouteTestData.Wkt([.. RouteTestData.NorthwardLine(RouteLongitude + 0.001, RouteLatitude, 2000).Reverse()]);
        var inbound = await database.InsertRouteAsync(line, "Inbound", "Published", 1, back, _ct);
        return new TrackingFleet(line.TenantId, line.LineId, outbound, inbound);
    }

    private async Task<T> GetAsync<T>(HttpClient client, string path, string token)
    {
        using var response = await client.GetWithAsync(path, _ct, bearer: token);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<T> PostAsync<T>(HttpClient client, string path, string token, object? body)
    {
        using var response = await client.PostAsDriverAsync(path, token, body, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }
}
