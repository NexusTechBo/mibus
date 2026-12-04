using System.Net;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class PocEnvironmentTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Production_WithLeftoverPocDevicesConfiguration_StartsAndRejectsTheOpaqueToken()
    {
        await using var api = new TrackingApiFactory("Production", new Dictionary<string, string>
        {
            ["Poc:Devices:0:Token"] = "poc-bus-1",
            ["Poc:Devices:0:TenantId"] = Guid.NewGuid().ToString(),
        });
        await using var connection = api.CreateHubConnection(accessToken: "poc-bus-1");
        await connection.StartAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(1, DateTimeOffset.UtcNow)), _ct));

        Assert.Contains("unauthorized", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Production_WithoutConfiguration_HasNoPocEndpoints()
    {
        await using var api = new TrackingApiFactory("Production");
        using var client = api.CreateClient();

        using var stats = await client.GetAsync("/poc/stats", _ct);
        using var csv = await client.GetAsync("/poc/positions.csv", _ct);

        Assert.Equal(HttpStatusCode.NotFound, stats.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, csv.StatusCode);
    }

    [Fact]
    public async Task Development_PocStatsAndCsv_ReflectReceivedPositionsOfTheShift()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var now = api.Clock.Now;
        await api.SendAsync(
            driving.Token,
            Batch(Position(1, now.AddSeconds(-40), speedKmh: 201, heading: 360), Position(2, now.AddSeconds(-10)), Position(2, now.AddSeconds(-10))),
            _ct);
        await api.SendAsync(driving.Token, Batch(Position(1, now.AddSeconds(-5), accuracyM: 99), Position(2, start.AddMinutes(-5))), _ct);

        using var stats = JsonDocument.Parse(await client.GetStringAsync("/poc/stats", _ct));
        using var csvResponse = await client.GetAsync("/poc/positions.csv", _ct);
        var csv = await csvResponse.Content.ReadAsStringAsync(_ct);

        var device = Assert.Single(stats.RootElement.GetProperty("devices").EnumerateArray());
        Assert.Equal("Hub", device.GetProperty("transport").GetString());
        Assert.Equal(driving.BusId, device.GetProperty("busId").GetGuid());
        Assert.Equal(driving.Fleet.LineId, device.GetProperty("lineId").GetGuid());
        Assert.Equal(driving.Driver.Id, device.GetProperty("driverId").GetGuid());
        Assert.Equal(driving.Shift.Id, device.GetProperty("shiftId").GetGuid());
        Assert.Equal("Outbound", device.GetProperty("direction").GetString());
        Assert.True(device.GetProperty("shiftActive").GetBoolean());
        Assert.Equal(2, device.GetProperty("batches").GetInt64());
        Assert.Equal(5, device.GetProperty("received").GetInt64());
        Assert.Equal(1, device.GetProperty("duplicates").GetInt64());
        Assert.Equal(1, device.GetProperty("rejectedLowAccuracy").GetInt64());
        Assert.Equal(1, device.GetProperty("rejectedOutsideShift").GetInt64());
        Assert.Equal(1, device.GetProperty("gaps").GetInt32());
        Assert.Equal(2, device.GetProperty("sanitizedFields").GetInt64());
        Assert.True(device.GetProperty("latency").GetProperty("p95Ms").GetDouble() > 0);

        Assert.Equal("text/csv", csvResponse.Content.Headers.ContentType?.MediaType);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("receivedAt,busId,shiftId,direction,transport", lines[0], StringComparison.Ordinal);
        Assert.Contains("sanitizedFields", lines[0], StringComparison.Ordinal);
        Assert.Equal(6, lines.Length);
        Assert.Contains($",{driving.Shift.Id},Outbound,Hub,", lines[1], StringComparison.Ordinal);
    }
}
