using System.Threading.Channels;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;

namespace MiBus.IntegrationTests.Tracking;

internal static class HubTestExtensions
{
    public static HubConnection CreateHubConnection(this WebApplicationFactory<Program> api, string? accessToken = null, string query = "")
    {
        var server = api.Server;
        return new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/tracking" + query), options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                if (accessToken is not null)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
    }

    public static async Task<BusMovedReceiver> StartReceiverAsync(this WebApplicationFactory<Program> api, CancellationToken cancellationToken)
    {
        var receiver = new BusMovedReceiver(api.CreateHubConnection());
        await receiver.Connection.StartAsync(cancellationToken);
        return receiver;
    }

    public static async Task<PositionBatchResult> SendAsync(
        this WebApplicationFactory<Program> api,
        string token,
        object batch,
        CancellationToken cancellationToken)
    {
        await using var driver = api.CreateHubConnection(accessToken: token);
        await driver.StartAsync(cancellationToken);
        return await driver.InvokeAsync<PositionBatchResult>("SendPositions", batch, cancellationToken);
    }
}

internal sealed class BusMovedReceiver : IAsyncDisposable
{
    private readonly Channel<BusMoved> _events = Channel.CreateUnbounded<BusMoved>();

    public BusMovedReceiver(HubConnection connection)
    {
        Connection = connection;
        Connection.On<BusMoved>("BusMoved", busMoved => _events.Writer.TryWrite(busMoved));
    }

    public HubConnection Connection { get; }

    public Task<BusMoved[]> JoinLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken) =>
        Connection.InvokeAsync<BusMoved[]>("JoinLine", lineId, direction, cancellationToken);

    public async Task<BusMoved> NextAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _events.Reader.ReadAsync(timeout.Token);
    }

    public bool HasPending => _events.Reader.TryPeek(out _);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
