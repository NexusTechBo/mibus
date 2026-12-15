using MiBus.Application.Tracking.Contracts;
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

public sealed class TenantLineHubTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task JoinTenantLine_ReceivesOnlyThatLine_EveryPositionAndItsRemovals()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var onA = await api.StartDrivingAsync(client, _ct);
        var lineB = await database.CreateFleetAsync(_ct, tenantId: onA.Fleet.TenantId);
        var onB = await api.StartDrivingAsync(client, _ct, fleet: lineB);
        await api.SendAsync(onA.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-5), northM: 300)), _ct);
        await api.SendAsync(onB.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-5), northM: 300)), _ct);
        await using var panel = await api.StartPanelWithCookieAsync(onA.Fleet.TenantId, _ct);

        var snapshot = await panel.JoinTenantLineAsync(onA.Fleet.LineId, _ct);
        await api.SendAsync(onB.Token, Batch(OnRoute(2, api.Clock.Now.AddSeconds(-2), northM: 350)), _ct);
        var secondA = OnRoute(2, api.Clock.Now.AddSeconds(-2), northM: 350);
        var thirdA = OnRoute(3, api.Clock.Now.AddSeconds(-1), northM: 400);
        await api.SendAsync(onA.Token, Batch(secondA), _ct);
        await api.SendAsync(onA.Token, Batch(thirdA), _ct);
        var first = await panel.NextAsync();
        var second = await panel.NextAsync();
        using (var switched = await client.PostAsDriverAsync(
            $"/driver/shifts/{onA.Shift.Id}/trips/switch-direction", onA.Token, new { direction = "Inbound" }, _ct))
        {
            switched.EnsureSuccessStatusCode();
        }

        var directionChanged = await panel.NextRemovedAsync();
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        await api.SendAsync(onA.Token, Batch(OnRoute(4, api.Clock.Now.AddSeconds(-1), northM: 1950, eastM: 100)), _ct);
        var inbound = await panel.NextAsync();
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        using (var ended = await client.PostAsDriverAsync($"/driver/shifts/{onA.Shift.Id}/end", onA.Token, null, _ct))
        {
            ended.EnsureSuccessStatusCode();
        }

        var shiftEnded = await panel.NextRemovedAsync();
        await Task.Delay(300, _ct);

        var only = Assert.Single(snapshot);
        Assert.Equal((onA.BusId, onA.Fleet.LineId), (only.BusId, only.LineId));
        Assert.Equal((onA.BusId, secondA.RecordedAt, thirdA.RecordedAt), (first.BusId, first.RecordedAt, second.RecordedAt));
        Assert.Equal(new BusRemoved(onA.BusId, onA.Fleet.LineId, Direction.Outbound, BusRemovedReason.DirectionChanged), directionChanged);
        Assert.Equal((onA.BusId, Direction.Inbound), (inbound.BusId, inbound.Direction));
        Assert.Equal(new BusRemoved(onA.BusId, onA.Fleet.LineId, Direction.Inbound, BusRemovedReason.ShiftEnded), shiftEnded);
        Assert.False(panel.HasPending);
        Assert.False(panel.HasPendingRemoval);
    }

    [Fact]
    public async Task SwitchingBetweenTenantAndLine_DoesNotDuplicateEvents_AndLeavingStopsThem()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var panel = await api.StartReceiverAsync(_ct, accessToken: api.PanelToken(driving.Fleet.TenantId, UserRole.TenantAdmin));

        await panel.JoinTenantAsync(_ct);
        await panel.JoinTenantLineAsync(driving.Fleet.LineId, _ct);
        var firstPosition = OnRoute(1, api.Clock.Now.AddSeconds(-2), northM: 300);
        await api.SendAsync(driving.Token, Batch(firstPosition), _ct);
        var afterLine = await panel.NextAsync();
        await Task.Delay(300, _ct);
        var duplicatedWithLine = panel.HasPending;
        await panel.JoinTenantAsync(_ct);
        var secondPosition = OnRoute(2, api.Clock.Now.AddSeconds(-1), northM: 350);
        await api.SendAsync(driving.Token, Batch(secondPosition), _ct);
        var afterTenant = await panel.NextAsync();
        await Task.Delay(300, _ct);
        var duplicatedWithTenant = panel.HasPending;
        await panel.Connection.InvokeAsync("LeaveTenant", _ct);
        await panel.JoinTenantLineAsync(driving.Fleet.LineId, _ct);
        await panel.Connection.InvokeAsync("LeaveTenantLine", driving.Fleet.LineId, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        await api.SendAsync(driving.Token, Batch(OnRoute(3, api.Clock.Now.AddSeconds(-1), northM: 400)), _ct);
        await Task.Delay(500, _ct);

        Assert.Equal((firstPosition.RecordedAt, false), (afterLine.RecordedAt, duplicatedWithLine));
        Assert.Equal((secondPosition.RecordedAt, false), (afterTenant.RecordedAt, duplicatedWithTenant));
        Assert.False(panel.HasPending);
    }

    [Fact]
    public async Task JoinTenantLine_OtherCentralsOrUnknownLine_FailsWithLineNotFound_AndRequiresStaff()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var foreign = await database.CreateFleetAsync(_ct);
        await using var operatorPanel = await api.StartReceiverAsync(_ct, accessToken: api.PanelToken(driving.Fleet.TenantId));
        await using var anonymous = await api.StartReceiverAsync(_ct);
        await using var driver = await api.StartReceiverAsync(_ct, accessToken: driving.Token);

        var otherCentral = await Assert.ThrowsAsync<HubException>(() => operatorPanel.JoinTenantLineAsync(foreign.LineId, _ct));
        var unknown = await Assert.ThrowsAsync<HubException>(() => operatorPanel.JoinTenantLineAsync(Guid.NewGuid(), _ct));
        var own = await operatorPanel.JoinTenantLineAsync(driving.Fleet.LineId, _ct);
        var anonymousError = await Assert.ThrowsAsync<HubException>(() => anonymous.JoinTenantLineAsync(driving.Fleet.LineId, _ct));
        var driverError = await Assert.ThrowsAsync<HubException>(() => driver.JoinTenantLineAsync(driving.Fleet.LineId, _ct));

        Assert.Contains("line-not-found: La línea no existe o no es de su central.", otherCentral.Message, StringComparison.Ordinal);
        Assert.Contains("line-not-found:", unknown.Message, StringComparison.Ordinal);
        Assert.Empty(own);
        Assert.Contains("unauthorized", anonymousError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unauthorized", driverError.Message, StringComparison.OrdinalIgnoreCase);
    }
}
