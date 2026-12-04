using System.Net;
using MiBus.Application.Identity;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Tracking;

internal sealed record TrackingFleet(Guid TenantId, Guid LineId, Guid OutboundRouteId, Guid InboundRouteId)
{
    public TestLine Line => new(TenantId, LineId);
}

internal sealed record TrackingDriver(Guid Id, Guid TenantId, string DeviceId, string Ci);

internal sealed record OnShift(TrackingFleet Fleet, Guid BusId, TrackingDriver Driver, string Token, DriverShiftResponse Shift);

internal static class TrackingScenario
{
    public const double Longitude = -66.1570;
    public const double RouteLongitude = -66.5000;
    public const double RouteLatitude = -17.7000;

    public static async Task<TrackingFleet> CreateFleetAsync(
        this PostgresFixture database,
        CancellationToken cancellationToken,
        Guid? tenantId = null,
        bool withInbound = true)
    {
        var line = await database.CreateLineAsync(cancellationToken, tenantId);
        var path = RouteTestData.Wkt(RouteTestData.NorthwardLine(RouteLongitude, RouteLatitude, 2000));
        var back = RouteTestData.Wkt([.. RouteTestData.NorthwardLine(RouteLongitude + 0.001, RouteLatitude, 2000).Reverse()]);
        var outbound = await database.InsertRouteAsync(line, "Outbound", "Published", 1, path, cancellationToken);
        var inbound = withInbound
            ? await database.InsertRouteAsync(line, "Inbound", "Published", 1, back, cancellationToken)
            : Guid.Empty;
        return new TrackingFleet(line.TenantId, line.LineId, outbound, inbound);
    }

    public static async Task<Guid> AddBusAsync(
        this PostgresFixture database,
        TrackingFleet fleet,
        CancellationToken cancellationToken,
        string? internalNumber = null,
        string status = "Active",
        Guid? lineId = null)
    {
        var id = Guid.CreateVersion7();
        var suffix = TestData.Unique(7);
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO buses (id, tenant_id, line_id, owner_id, plate, internal_number, vehicle_type, capacity, status, created_at, updated_at)
            VALUES (@id, @tenant, @line, NULL, 'T' || @suffix, @number, 'Micro', 30, @status, now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", fleet.TenantId);
        command.Parameters.AddWithValue("line", lineId ?? fleet.LineId);
        command.Parameters.AddWithValue("suffix", suffix);
        command.Parameters.AddWithValue("number", internalNumber ?? suffix[..4]);
        command.Parameters.AddWithValue("status", status);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return id;
    }

    public static async Task<TrackingDriver> AddDriverAsync(this PostgresFixture database, Guid tenantId, CancellationToken cancellationToken)
    {
        var deviceId = "phone-" + TestData.Unique();
        var driver = await database.CreateDriverAsync(tenantId, cancellationToken, deviceId: deviceId);
        return new TrackingDriver(driver.Id, tenantId, deviceId, driver.Ci);
    }

    public static string TokenFor(this WebApplicationFactory<Program> api, TrackingDriver driver) =>
        api.Services.GetRequiredService<IAuthTokenIssuer>().IssueDriverAccessToken(driver.Id, driver.TenantId, driver.DeviceId).Value;

    public static Task<HttpResponseMessage> PostAsDriverAsync(
        this HttpClient client,
        string path,
        string token,
        object? body,
        CancellationToken cancellationToken) =>
        client.PostJsonAsync(path, body ?? new { }, cancellationToken, origin: null, bearer: token);

    public static async Task<DriverShiftResponse> StartShiftAsync(
        this HttpClient client,
        string token,
        Guid busId,
        Direction direction,
        CancellationToken cancellationToken,
        bool takeover = false)
    {
        using var response = await client.PostAsDriverAsync("/driver/shifts", token, new { busId, direction, takeover }, cancellationToken);
        return await response.ExpectAsync<DriverShiftResponse>(HttpStatusCode.Created, cancellationToken);
    }

    public static async Task<OnShift> StartDrivingAsync(
        this IdentityApiFactory api,
        HttpClient client,
        CancellationToken cancellationToken,
        Direction direction = Direction.Outbound,
        TrackingFleet? fleet = null)
    {
        fleet ??= await api.Database.CreateFleetAsync(cancellationToken);
        var busId = await api.Database.AddBusAsync(fleet, cancellationToken);
        var driver = await api.Database.AddDriverAsync(fleet.TenantId, cancellationToken);
        var token = api.TokenFor(driver);
        var shift = await client.StartShiftAsync(token, busId, direction, cancellationToken);
        return new OnShift(fleet, busId, driver, token, shift);
    }

    public static PositionDto Position(
        long seq,
        DateTimeOffset recordedAt,
        double lat = -17.3935,
        double accuracyM = 8.5,
        double? speedKmh = 23.4,
        double? heading = 270) =>
        new(seq, lat, Longitude, accuracyM, recordedAt, speedKmh, heading);

    public static PositionBatch Batch(params PositionDto[] positions) => new(Guid.NewGuid(), positions);
}
