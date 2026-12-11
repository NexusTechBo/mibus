using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using MiBus.Api.Tracking;
using MiBus.Application.Public;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Live;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class PassengerBroadcastTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task LineBusMoved_CarriesTheRouteId_AndCoordinatesRoundedToFiveDecimals_InTheHubAndInRest()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        var position = Position(1, api.Clock.Now.AddSeconds(-2), lat: -17.4012345678901) with { Lng = -66.1612345678901 };

        await api.SendAsync(driving.Token, Batch(position), _ct);

        var moved = await receiver.NextLineAsync();
        var snapshot = Assert.Single(await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct));
        using var response = await client.GetAsync($"/public/lines/{driving.Fleet.LineId}/buses?dir=Outbound", _ct);
        var rest = Assert.Single(await response.ExpectAsync<List<PublicLiveBusResponse>>(HttpStatusCode.OK, _ct));
        Assert.Equal((driving.Fleet.OutboundRouteId, -17.40123, -66.16123), (moved.RouteId, moved.Lat, moved.Lng));
        Assert.Equal((moved.RouteId, moved.Lat, moved.Lng), (snapshot.RouteId, snapshot.Lat, snapshot.Lng));
        Assert.Equal((moved.RouteId, moved.Lat, moved.Lng), (rest.RouteId, rest.Lat, rest.Lng));
    }

    [Fact]
    public async Task WithALineInterval_TheLineGroupIsLimitedPerBus_AndTheCentralReceivesEverything()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["Tracking:LineBroadcastMinInterval"] = "00:00:10",
        });
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await using var panel = await api.StartPanelWithCookieAsync(driving.Fleet.TenantId, _ct);
        await panel.JoinTenantAsync(_ct);
        var start = api.Clock.Now.AddSeconds(-30);

        await api.SendAsync(driving.Token, Batch(Position(1, start)), _ct);
        await api.SendAsync(driving.Token, Batch(Position(2, start.AddSeconds(5))), _ct);
        await api.SendAsync(driving.Token, Batch(Position(3, start.AddSeconds(10))), _ct);

        Assert.Equal([start, start.AddSeconds(5), start.AddSeconds(10)], [(await panel.NextAsync()).RecordedAt, (await panel.NextAsync()).RecordedAt, (await panel.NextAsync()).RecordedAt]);
        Assert.Equal([start, start.AddSeconds(10)], [(await passenger.NextLineAsync()).RecordedAt, (await passenger.NextLineAsync()).RecordedAt]);
        Assert.False(passenger.HasPendingLine);
        Assert.False(passenger.HasPending);
        Assert.False(panel.HasPendingLine);
    }

    [Fact]
    public async Task TheLineGroupReceivesOnlyTheReducedLineBusMoved_AndTheCentralOnlyTheFullBusMoved()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        var raw = Channel.CreateUnbounded<JsonElement>();
        await using var rawPassenger = api.CreateHubConnection();
        rawPassenger.On<JsonElement>("LineBusMoved", json => raw.Writer.TryWrite(json));
        await rawPassenger.StartAsync(_ct);
        await rawPassenger.InvokeAsync<JsonElement>("JoinLine", driving.Fleet.LineId, Direction.Outbound, _ct);
        await using var panel = await api.StartPanelWithCookieAsync(driving.Fleet.TenantId, _ct);
        await panel.JoinTenantAsync(_ct);
        var recordedAt = api.Clock.Now.AddSeconds(-2);

        await api.SendAsync(driving.Token, Batch(Position(1, recordedAt, lat: -17.4, speedKmh: null)), _ct);

        var line = await passenger.NextLineAsync();
        var full = await panel.NextAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var json = await raw.Reader.ReadAsync(timeout.Token);
        Assert.Equal(LiveBusMessages.ToLineBusMoved(full), line);
        Assert.Equal((driving.Fleet.LineId, Direction.Outbound, driving.Shift.Bus.Plate), (full.LineId, full.Direction, full.Plate));
        var names = json.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Superset(new HashSet<string>(["busId", "lat", "lng", "heading", "recordedAt", "internalNumber", "routeId"]), names);
        Assert.Empty(names.Intersect(["lineId", "direction", "plate", "routeLengthM", "speedKmh", "occupancy", "avgSpeedKmh"]));
        Assert.DoesNotContain(json.EnumerateObject(), property => property.Value.ValueKind == JsonValueKind.Null);
        Assert.False(passenger.HasPending);
        Assert.False(panel.HasPendingLine);
    }

    [Fact]
    public async Task TrackingHub_KeepAliveIsTenSecondsByDefault_AndConfigurable()
    {
        await using var byDefault = new IdentityApiFactory(database);
        await using var configured = new IdentityApiFactory(database, settings: new Dictionary<string, string> { ["SignalR:KeepAliveInterval"] = "00:00:05" });

        var defaults = byDefault.Services.GetRequiredService<IOptions<HubOptions<TrackingHub>>>().Value;
        var custom = configured.Services.GetRequiredService<IOptions<HubOptions<TrackingHub>>>().Value;

        Assert.Equal((TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)), (defaults.KeepAliveInterval, defaults.ClientTimeoutInterval));
        Assert.Equal((TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)), (custom.KeepAliveInterval, custom.ClientTimeoutInterval));
    }

    [Theory]
    [InlineData("00:00:10", true)]
    [InlineData("00:00:01", true)]
    [InlineData("00:00:11", false)]
    [InlineData("00:00:15", false)]
    [InlineData("00:00:00", false)]
    public void KeepAliveInterval_MustLeaveTwoPingsWithinThePassengerServerTimeout(string value, bool accepted)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [TrackingServiceCollectionExtensions.KeepAliveIntervalKey] = value })
            .Build();

        if (accepted)
        {
            Assert.Equal(TimeSpan.Parse(value, System.Globalization.CultureInfo.InvariantCulture), TrackingServiceCollectionExtensions.KeepAliveInterval(configuration));
        }
        else
        {
            var error = Assert.Throws<InvalidOperationException>(() => TrackingServiceCollectionExtensions.KeepAliveInterval(configuration));
            Assert.Contains("como máximo 10 s", error.Message, StringComparison.Ordinal);
        }
    }
}
