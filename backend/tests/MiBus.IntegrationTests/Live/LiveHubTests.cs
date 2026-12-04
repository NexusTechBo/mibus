using MiBus.Domain;
using MiBus.Domain.Identity;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Live;

public sealed class LiveHubTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Passenger_ReceivesBusMovedWithProgressAndBusIdentity()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);

        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 1200, eastM: 8)), _ct);

        var moved = await passenger.NextAsync();
        Assert.InRange(moved.ProgressM!.Value, 1200 - 15, 1200 + 15);
        Assert.InRange(moved.RouteLengthM!.Value, 1970, 2010);
        Assert.Equal((driving.Shift.Bus.InternalNumber, driving.Shift.Bus.Plate), (moved.InternalNumber, moved.Plate));
        Assert.Null(moved.Occupancy);
        Assert.Null(moved.AvgSpeedKmh);
    }

    [Fact]
    public async Task Panel_JoinTenant_WithCookieAndOrigin_OrBearer_ReceivesTheBusesOfItsCentral()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-5), northM: 300)), _ct);
        await using var cookiePanel = await api.StartPanelWithCookieAsync(driving.Fleet.TenantId, _ct);
        await using var bearerPanel = await api.StartReceiverAsync(_ct, accessToken: api.PanelToken(driving.Fleet.TenantId, UserRole.TenantAdmin));
        await using var otherPanel = await api.StartReceiverAsync(_ct, accessToken: api.PanelToken(Guid.NewGuid()));

        var cookieSnapshot = await cookiePanel.JoinTenantAsync(_ct);
        var bearerSnapshot = await bearerPanel.JoinTenantAsync(_ct);
        var otherSnapshot = await otherPanel.JoinTenantAsync(_ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(2, api.Clock.Now.AddSeconds(-1), northM: 350)), _ct);

        Assert.Equal(driving.BusId, Assert.Single(cookieSnapshot).BusId);
        Assert.Equal(driving.BusId, Assert.Single(bearerSnapshot).BusId);
        Assert.Empty(otherSnapshot);
        Assert.Equal(driving.BusId, (await cookiePanel.NextAsync()).BusId);
        Assert.Equal(driving.BusId, (await bearerPanel.NextAsync()).BusId);
        await Task.Delay(300, _ct);
        Assert.False(otherPanel.HasPending);
    }

    [Fact]
    public async Task JoinTenant_AnonymousOrDriver_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var anonymous = await api.StartReceiverAsync(_ct);
        await using var driver = await api.StartReceiverAsync(_ct, accessToken: driving.Token);

        var anonymousError = await Assert.ThrowsAsync<HubException>(() => anonymous.JoinTenantAsync(_ct));
        var driverError = await Assert.ThrowsAsync<HubException>(() => driver.JoinTenantAsync(_ct));

        Assert.Contains("unauthorized", anonymousError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unauthorized", driverError.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CookiePanel_WithoutOrigin_CannotConnect()
    {
        await using var api = new IdentityApiFactory(database);

        await Assert.ThrowsAnyAsync<Exception>(() => api.StartPanelWithCookieAsync(Guid.NewGuid(), _ct, origin: null));
    }

    [Fact]
    public async Task JoinLine_NotPublicLine_FailsWithLineNotFound()
    {
        await using var api = new IdentityApiFactory(database);
        var inactive = await database.CreateLineAsync(_ct, lineActive: false);
        var suspended = await database.CreateLineAsync(_ct, tenantStatus: "Suspended");
        await using var passenger = await api.StartReceiverAsync(_ct);

        foreach (var lineId in new[] { Guid.NewGuid(), inactive.LineId, suspended.LineId })
        {
            var error = await Assert.ThrowsAsync<HubException>(() => passenger.JoinLineAsync(lineId, Direction.Outbound, _ct));
            Assert.Contains("line-not-found: La línea no existe o no está disponible.", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task JoinLine_FifthGroup_FailsWithTooManyLines()
    {
        await using var api = new IdentityApiFactory(database);
        var lines = new List<TestLine>();
        for (var i = 0; i < 3; i++)
        {
            lines.Add(await database.CreateLineAsync(_ct));
        }

        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(lines[0].LineId, Direction.Outbound, _ct);
        await passenger.JoinLineAsync(lines[0].LineId, Direction.Inbound, _ct);
        await passenger.JoinLineAsync(lines[1].LineId, Direction.Outbound, _ct);
        await passenger.JoinLineAsync(lines[1].LineId, Direction.Inbound, _ct);
        await passenger.JoinLineAsync(lines[1].LineId, Direction.Inbound, _ct);

        var error = await Assert.ThrowsAsync<HubException>(() => passenger.JoinLineAsync(lines[2].LineId, Direction.Outbound, _ct));
        await passenger.Connection.InvokeAsync("LeaveLine", lines[0].LineId, Direction.Inbound, _ct);
        var afterLeaving = await passenger.JoinLineAsync(lines[2].LineId, Direction.Outbound, _ct);

        Assert.Contains("too-many-lines:", error.Message, StringComparison.Ordinal);
        Assert.Empty(afterLeaving);
    }

    [Fact]
    public async Task JoinLine_AfterTwentyUnknownLines_FailsWithTooManyAttemptsAndClosesTheConnection()
    {
        await using var api = new IdentityApiFactory(database);
        await using var passenger = await api.StartReceiverAsync(_ct);
        var closed = new TaskCompletionSource();
        passenger.Connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };

        for (var i = 0; i < MiBus.Api.Tracking.TrackingHub.MaxFailedJoinAttempts; i++)
        {
            var notFound = await Assert.ThrowsAsync<HubException>(() => passenger.JoinLineAsync(Guid.NewGuid(), Direction.Outbound, _ct));
            Assert.Contains("line-not-found:", notFound.Message, StringComparison.Ordinal);
        }

        var error = await Assert.ThrowsAnyAsync<Exception>(() => passenger.JoinLineAsync(Guid.NewGuid(), Direction.Outbound, _ct));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10), _ct);

        Assert.True(error is HubException or TaskCanceledException or InvalidOperationException, error.ToString());
    }
}
