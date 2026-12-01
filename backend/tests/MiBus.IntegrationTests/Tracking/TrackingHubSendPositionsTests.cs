using System.Net;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.PocData;

namespace MiBus.IntegrationTests.Tracking;

public sealed class TrackingHubSendPositionsTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task SendPositions_WithBearerToken_ReturnsConfirmationAndBroadcasts()
    {
        await using var api = new TrackingApiFactory();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Inbound, _ct);
        await using var driver = api.CreateHubConnection(accessToken: Bus2Token);
        await driver.StartAsync(_ct);
        var now = DateTimeOffset.UtcNow;

        var result = await driver.InvokeAsync<PositionBatchResult>(
            "SendPositions",
            Batch(Position(1, now.AddSeconds(-6)), Position(1, now.AddSeconds(-6)), Position(2, now.AddSeconds(-1), lat: -17.5)),
            _ct);

        Assert.Equal(new(2, 1, 0, 2), result);
        var moved = await receiver.NextAsync();
        Assert.Equal(Bus2, moved.BusId);
        Assert.Equal(Direction.Inbound, moved.Direction);
        Assert.Equal(-17.5, moved.Lat);
    }

    [Fact]
    public async Task SendPositions_WithNullSpeedAndHeading_IsAccepted()
    {
        await using var api = new TrackingApiFactory();
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);

        var result = await driver.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(1, DateTimeOffset.UtcNow.AddSeconds(-1), speedKmh: null, heading: null)), _ct);

        Assert.Equal(new(1, 0, 0, 1), result);
    }

    [Fact]
    public async Task SendPositions_HeadingOutOfRange_IsAcceptedAndBroadcastAsNull()
    {
        await using var api = new TrackingApiFactory();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);

        var result = await driver.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(1, DateTimeOffset.UtcNow.AddSeconds(-1), speedKmh: 201, heading: -5)), _ct);

        Assert.Equal(new(1, 0, 0, 1), result);
        var moved = await receiver.NextAsync();
        Assert.Null(moved.SpeedKmh);
        Assert.Null(moved.Heading);
    }

    [Fact]
    public async Task SendPositions_WithAccessTokenInQuery_Works()
    {
        await using var api = new TrackingApiFactory();
        await using var driver = api.CreateHubConnection(query: $"?access_token={Bus1Token}");
        await driver.StartAsync(_ct);

        var result = await driver.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(9, DateTimeOffset.UtcNow.AddSeconds(-1))), _ct);

        Assert.Equal(new(1, 0, 0, 9), result);
    }

    [Fact]
    public async Task SendPositions_MaxBatchSize_FitsInHubMessage()
    {
        await using var api = new TrackingApiFactory();
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);
        var start = DateTimeOffset.UtcNow.AddHours(-1);
        var positions = Enumerable.Range(1, 500).Select(seq => Position(seq, start.AddSeconds(seq * 5))).ToArray();

        var result = await driver.InvokeAsync<PositionBatchResult>("SendPositions", Batch(positions), _ct);

        Assert.Equal(new(500, 0, 0, 500), result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("token-desconocido")]
    public async Task SendPositions_WithoutValidToken_Fails(string? token)
    {
        await using var api = new TrackingApiFactory();
        await using var connection = api.CreateHubConnection(accessToken: token);
        await connection.StartAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(1, DateTimeOffset.UtcNow)), _ct));
        Assert.Contains("unauthorized", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendPositions_InvalidBatch_FailsWithValidationMessage()
    {
        await using var api = new TrackingApiFactory();
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() => driver.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(), _ct));
        Assert.Contains("entre 1 y 500", error.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string, string> InvalidBatches()
    {
        var now = DateTimeOffset.UtcNow;
        return new()
        {
            { "emptySession", JsonSerializer.Serialize(new PositionBatch(Guid.Empty, [Position(1, now)]), JsonSerializerOptions.Web) },
            { "unordered", JsonSerializer.Serialize(Batch(Position(2, now), Position(1, now)), JsonSerializerOptions.Web) },
            { "tooMany", JsonSerializer.Serialize(Batch([.. Enumerable.Range(1, 501).Select(seq => Position(seq, now))]), JsonSerializerOptions.Web) },
            { "noPositions", $$"""{ "sessionId": "{{Guid.NewGuid()}}" }""" },
            { "noSessionId", $$"""{ "positions": [ { "seq": 1, "lat": -17.39, "lng": -66.15, "accuracyM": 5, "recordedAt": "{{now:O}}" } ] }""" },
            { "numberAsString", $$"""{ "sessionId": "{{Guid.NewGuid()}}", "positions": [ { "seq": "1", "lat": -17.39, "lng": -66.15, "accuracyM": 5, "recordedAt": "{{now:O}}" } ] }""" },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidBatches))]
    public async Task SendPositions_InvalidOrIncompleteBatch_FailsWithInvalidBatchPrefix(string name, string json)
    {
        await using var api = new TrackingApiFactory();
        using var batch = JsonDocument.Parse(json);

        var error = await Assert.ThrowsAsync<HubException>(() => SendAsync(api, Bus1Token, batch.RootElement, _ct));

        Assert.True(error.Message.Contains("HubException: invalid-batch: ", StringComparison.Ordinal), $"{name}: {error.Message}");
    }

    [Fact]
    public async Task Negotiate_FromDevPanelOrigin_CorsAllowsCredentials()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/hubs/tracking/negotiate?negotiateVersion=1");
        request.Headers.Add("Origin", "http://localhost:4200");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,x-requested-with");

        using var response = await client.SendAsync(request, _ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:4200", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
    }
}
