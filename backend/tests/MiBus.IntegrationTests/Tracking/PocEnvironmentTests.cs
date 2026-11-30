using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.PocData;

namespace MiBus.IntegrationTests.Tracking;

/// <summary>El esquema <c>PocDevice</c> y los endpoints <c>/poc/*</c> existen solo en Development.</summary>
public sealed class PocEnvironmentTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Production_WithPocDevicesConfigured_FailsToStart()
    {
        await using var api = new TrackingApiFactory("Production", OtherLineDeviceSettings);

        var error = Record.Exception(() => api.CreateClient());

        Assert.NotNull(error);
        var messages = Flatten(error).Select(e => e.Message);
        Assert.Contains(messages, m => m.Contains("Poc:Devices", StringComparison.Ordinal)
            && m.Contains("Development", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Production_WithoutConfiguration_HasNoPocDeviceSchemeNorPocEndpoints()
    {
        await using var api = new TrackingApiFactory("Production");
        using var client = api.CreateClient();

        using var post = await PostPositionsAsync(client, Bus1Token, Batch(Position(1, DateTimeOffset.UtcNow)), _ct);
        using var stats = await client.GetAsync("/poc/stats", _ct);
        using var csv = await client.GetAsync("/poc/positions.csv", _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, post.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, stats.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, csv.StatusCode);
    }

    [Fact]
    public async Task Production_HubSendPositionsWithPocToken_Fails()
    {
        await using var api = new TrackingApiFactory("Production");
        await using var connection = api.CreateHubConnection(accessToken: Bus1Token);
        await connection.StartAsync(_ct);

        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(1, DateTimeOffset.UtcNow)), _ct));
    }

    [Fact]
    public async Task Development_PocStatsAndCsv_ReflectReceivedPositions()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var now = DateTimeOffset.UtcNow;
        await SendAsync(client, Bus1Token, Batch(Position(1, now.AddSeconds(-40), speedKmh: 201, heading: 360), Position(2, now.AddSeconds(-10)), Position(2, now.AddSeconds(-10))), _ct);
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);
        await driver.InvokeAsync<PositionBatchResult>("SendPositions", Batch(Position(1, now.AddSeconds(-5), accuracyM: 99)), _ct);

        using var stats = JsonDocument.Parse(await client.GetStringAsync("/poc/stats", _ct));
        using var csvResponse = await client.GetAsync("/poc/positions.csv", _ct);
        var csv = await csvResponse.Content.ReadAsStringAsync(_ct);

        var devices = stats.RootElement.GetProperty("devices").EnumerateArray().ToList();
        Assert.Equal(2, devices.Count);
        var http = devices.Single(d => d.GetProperty("transport").GetString() == "Http");
        Assert.Equal(Bus1, http.GetProperty("busId").GetGuid());
        Assert.Equal(3, http.GetProperty("received").GetInt64());
        Assert.Equal(1, http.GetProperty("duplicates").GetInt64());
        Assert.Equal(1, http.GetProperty("gaps").GetInt32());
        Assert.Equal(2, http.GetProperty("sanitizedFields").GetInt64());
        Assert.True(http.GetProperty("latency").GetProperty("p95Ms").GetDouble() > 0);
        var hub = devices.Single(d => d.GetProperty("transport").GetString() == "Hub");
        Assert.Equal(1, hub.GetProperty("rejectedLowAccuracy").GetInt64());

        Assert.Equal("text/csv", csvResponse.Content.Headers.ContentType?.MediaType);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("receivedAt,busId,transport", lines[0], StringComparison.Ordinal);
        Assert.Contains("sanitizedFields", lines[0], StringComparison.Ordinal);
        Assert.Equal(5, lines.Length);
    }

    private static IEnumerable<Exception> Flatten(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }
        }
    }
}
