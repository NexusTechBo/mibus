using System.Net;
using MiBus.Application.Tracking.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class PocEnvironmentTests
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

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task PocEndpoints_NoLongerExist(string environment)
    {
        await using var api = new TrackingApiFactory(environment);
        using var client = api.CreateClient();

        using var stats = await client.GetAsync("/poc/stats", _ct);
        using var csv = await client.GetAsync("/poc/positions.csv", _ct);

        Assert.Equal(HttpStatusCode.NotFound, stats.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, csv.StatusCode);
    }
}
