using System.Net;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class TrackingHubSendPositionsTests(PostgresFixture database)
{
    private const string NoActiveShiftMarker = "HubException: no-active-shift: ";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task SendPositions_WithDriverJwtAndActiveShift_ReturnsConfirmationAndBroadcastsBusFromTheShift()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct, Direction.Inbound);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Inbound, _ct);
        await using var driver = api.CreateHubConnection(accessToken: driving.Token);
        await driver.StartAsync(_ct);
        var now = api.Clock.Now;

        var result = await driver.InvokeAsync<PositionBatchResult>(
            "SendPositions",
            Batch(Position(1, now.AddSeconds(-6)), Position(1, now.AddSeconds(-6)), Position(2, now.AddSeconds(-1), lat: -17.5)),
            _ct);

        Assert.Equal(new(2, 1, 0, 2), result with { Neighbors = null, Progress = null });
        var moved = await receiver.NextLineAsync();
        Assert.Equal(driving.BusId, moved.BusId);
        Assert.Equal(-17.5, moved.Lat);
    }

    [Fact]
    public async Task SendPositions_WithNullSpeedAndHeading_IsAccepted()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);

        var result = await api.SendAsync(
            driving.Token, Batch(Position(1, api.Clock.Now.AddSeconds(-1), speedKmh: null, heading: null)), _ct);

        Assert.Equal(new(1, 0, 0, 1), result with { Neighbors = null, Progress = null });
    }

    [Fact]
    public async Task SendPositions_WithAccessTokenInQuery_Works()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var driver = api.CreateHubConnection(query: $"?access_token={driving.Token}");
        await driver.StartAsync(_ct);

        var result = await driver.InvokeAsync<PositionBatchResult>("SendPositions", Batch(Position(9, api.Clock.Now.AddSeconds(-1))), _ct);

        Assert.Equal(new(1, 0, 0, 9), result with { Neighbors = null, Progress = null });
    }

    [Fact]
    public async Task SendPositions_MaxBatchSize_FitsInHubMessage()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromMinutes(45));
        var positions = Enumerable.Range(1, 500).Select(seq => Position(seq, start.AddSeconds(seq * 5))).ToArray();

        var result = await api.SendAsync(api.TokenFor(driving.Driver), Batch(positions), _ct);

        Assert.Equal(new(500, 0, 0, 500), result with { Neighbors = null, Progress = null });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("token-desconocido")]
    [InlineData("poc-bus-1")]
    public async Task SendPositions_WithoutValidToken_Fails(string? token)
    {
        await using var api = new IdentityApiFactory(database);
        await using var connection = api.CreateHubConnection(accessToken: token);
        await connection.StartAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<PositionBatchResult>(
            "SendPositions", Batch(Position(1, DateTimeOffset.UtcNow)), _ct));
        Assert.Contains("unauthorized", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SendPositions_WithoutActiveShift_FailsWithNoActiveShiftPrefix()
    {
        await using var api = new IdentityApiFactory(database);
        var fleet = await database.CreateFleetAsync(_ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(fleet.LineId, Direction.Outbound, _ct);

        var error = await Assert.ThrowsAsync<HubException>(() =>
            api.SendAsync(api.TokenFor(driver), Batch(Position(1, api.Clock.Now.AddSeconds(-1))), _ct));

        Assert.Contains(NoActiveShiftMarker, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("invalid-batch", error.Message, StringComparison.Ordinal);
        Assert.False(receiver.HasPendingLine);
    }

    [Fact]
    public async Task SendPositions_InvalidBatchWithoutShift_IsStillInvalidBatch()
    {
        await using var api = new IdentityApiFactory(database);
        var fleet = await database.CreateFleetAsync(_ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);

        var error = await Assert.ThrowsAsync<HubException>(() => api.SendAsync(api.TokenFor(driver), Batch(), _ct));

        Assert.Contains("HubException: invalid-batch: ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendPositions_AfterEndingTheShift_AcceptsQueuedPositionsWithoutBroadcast_ThenStopsAfterThirtyMinutes()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        var startedAt = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        using (var end = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        }

        var endedAt = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        var late = await api.SendAsync(
            api.TokenFor(driving.Driver),
            Batch(
                Position(1, startedAt.AddMinutes(-2)),
                Position(2, startedAt.AddMinutes(5)),
                Position(3, endedAt.AddSeconds(-1)),
                Position(4, endedAt.AddMinutes(1))),
            _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(29));
        var error = await Assert.ThrowsAsync<HubException>(() =>
            api.SendAsync(api.TokenFor(driving.Driver), Batch(Position(5, endedAt.AddSeconds(-2))), _ct));

        Assert.Equal(new(2, 0, 2, 4, ShiftClosed: true), late with { Neighbors = null, Progress = null });
        Assert.False(receiver.HasPendingLine);
        Assert.Empty(await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct));
        Assert.Contains(NoActiveShiftMarker, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendPositions_AfterTheShiftIsClosed_TheNextBatchReportsShiftClosed()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var driver = api.CreateHubConnection(accessToken: driving.Token);
        await driver.StartAsync(_ct);
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var active = await driver.InvokeAsync<JsonElement>("SendPositions", Batch(Position(1, api.Clock.Now.AddSeconds(-5))), _ct);
        using (var end = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromSeconds(30));
        var closed = await driver.InvokeAsync<JsonElement>("SendPositions", Batch(Position(2, api.Clock.Now.AddSeconds(-5))), _ct);

        Assert.False(active.GetProperty("shiftClosed").GetBoolean());
        Assert.True(closed.GetProperty("shiftClosed").GetBoolean());
        Assert.Equal(2, closed.GetProperty("lastSeq").GetInt64());
        Assert.Equal(1, closed.GetProperty("rejected").GetInt32());
    }

    [Fact]
    public async Task SendPositions_AfterSwitchingDirection_BroadcastsToTheNewDirection()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var inbound = await api.StartReceiverAsync(_ct);
        await inbound.JoinLineAsync(driving.Fleet.LineId, Direction.Inbound, _ct);
        await api.SendAsync(driving.Token, Batch(Position(1, api.Clock.Now.AddSeconds(-1))), _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        using (var response = await client.PostAsDriverAsync(
                   $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await api.SendAsync(driving.Token, Batch(Position(2, api.Clock.Now.AddSeconds(1), lat: -17.39)), _ct);

        var moved = await inbound.NextLineAsync();
        Assert.Equal((driving.BusId, -17.39), (moved.BusId, moved.Lat));
    }

    [Fact]
    public async Task SendPositions_InvalidBatch_FailsWithValidationMessage()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);

        var error = await Assert.ThrowsAsync<HubException>(() => api.SendAsync(driving.Token, Batch(), _ct));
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
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        using var batch = JsonDocument.Parse(json);

        var error = await Assert.ThrowsAsync<HubException>(() => api.SendAsync(driving.Token, batch.RootElement, _ct));

        Assert.True(error.Message.Contains("HubException: invalid-batch: ", StringComparison.Ordinal), $"{name}: {error.Message}");
    }

    [Fact]
    public async Task Negotiate_FromDevPanelOrigin_CorsAllowsCredentials()
    {
        await using var api = new IdentityApiFactory(database);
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

    [Fact]
    public async Task ResponsesToTheDevPanelOrigin_ExposeRetryAfterAndContentDisposition()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("Origin", "http://localhost:4200");

        using var response = await client.SendAsync(request, _ct);

        Assert.Equal("http://localhost:4200", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("Retry-After,Content-Disposition", Assert.Single(response.Headers.GetValues("Access-Control-Expose-Headers")));
    }
}
