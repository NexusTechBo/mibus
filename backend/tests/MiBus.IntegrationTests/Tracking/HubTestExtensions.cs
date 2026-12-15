using System.Text.Json.Serialization;
using System.Threading.Channels;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Tracking;

internal static class HubTestExtensions
{
    public static HubConnection CreateHubConnection(
        this WebApplicationFactory<Program> api,
        string? accessToken = null,
        string query = "",
        IReadOnlyDictionary<string, string>? headers = null)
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

                foreach (var (name, value) in headers ?? new Dictionary<string, string>())
                {
                    options.Headers[name] = value;
                }
            })
            .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();
    }

    public static async Task<BusMovedReceiver> StartReceiverAsync(
        this WebApplicationFactory<Program> api,
        CancellationToken cancellationToken,
        string? accessToken = null,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        var receiver = new BusMovedReceiver(api.CreateHubConnection(accessToken, headers: headers));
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
    private readonly Channel<LineBusMoved> _lineEvents = Channel.CreateUnbounded<LineBusMoved>();
    private readonly Channel<BusRemoved> _removed = Channel.CreateUnbounded<BusRemoved>();

    public BusMovedReceiver(HubConnection connection)
    {
        Connection = connection;
        Connection.On<BusMoved>("BusMoved", busMoved => _events.Writer.TryWrite(busMoved));
        Connection.On<LineBusMoved>("LineBusMoved", lineBusMoved => _lineEvents.Writer.TryWrite(lineBusMoved));
        Connection.On<BusRemoved>("BusRemoved", busRemoved => _removed.Writer.TryWrite(busRemoved));
    }

    public HubConnection Connection { get; }

    public Task<BusMoved[]> JoinLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken) =>
        Connection.InvokeAsync<BusMoved[]>("JoinLine", lineId, direction, cancellationToken);

    public Task<BusMoved[]> JoinTenantAsync(CancellationToken cancellationToken) =>
        Connection.InvokeAsync<BusMoved[]>("JoinTenant", cancellationToken);

    public Task<BusMoved[]> JoinTenantLineAsync(Guid lineId, CancellationToken cancellationToken) =>
        Connection.InvokeAsync<BusMoved[]>("JoinTenantLine", lineId, cancellationToken);

    public async Task<BusMoved> NextAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _events.Reader.ReadAsync(timeout.Token);
    }

    public async Task<LineBusMoved> NextLineAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _lineEvents.Reader.ReadAsync(timeout.Token);
    }

    public async Task<BusRemoved> NextRemovedAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _removed.Reader.ReadAsync(timeout.Token);
    }

    public bool HasPending => _events.Reader.TryPeek(out _);

    public bool HasPendingLine => _lineEvents.Reader.TryPeek(out _);

    public bool HasPendingRemoval => _removed.Reader.TryPeek(out _);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
