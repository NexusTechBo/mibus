using System.Net;
using System.Threading.Channels;
using MiBus.Application.Tracking.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Tracking;

internal sealed class TrackingApiFactory(
    string environment = "Development",
    IReadOnlyDictionary<string, string>? settings = null,
    IPAddress? remoteIpAddress = null,
    Action<IServiceCollection>? configureTestServices = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        if (environment == "Development")
        {
            builder.UseSetting("Poc:Devices:0:Token", PocData.Bus1Token);
            builder.UseSetting("Poc:Devices:1:Token", PocData.Bus2Token);
        }
        else
        {
            builder.UseSetting("Auth:Jwt:SigningKey", TestKeys.JwtSigningKey);
            builder.UseSetting("Auth:TotpEncryptionKey", TestKeys.TotpEncryptionKey);
            builder.UseSetting("Auth:AllowedOrigins:0", "https://panel.test.bo");
        }

        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(remoteIpAddress ?? IPAddress.Loopback));
            configureTestServices?.Invoke(services);
        });
    }

    private sealed class RemoteIpStartupFilter(IPAddress remoteIpAddress) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = remoteIpAddress;
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    public HubConnection CreateHubConnection(string? accessToken = null, string query = "")
    {
        var server = Server;
        return new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/tracking" + query), options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.SkipNegotiation = false;
                if (accessToken is not null)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
    }

    public async Task<BusMovedReceiver> StartReceiverAsync(CancellationToken cancellationToken)
    {
        var receiver = new BusMovedReceiver(CreateHubConnection());
        await receiver.Connection.StartAsync(cancellationToken);
        return receiver;
    }
}

internal static class TestKeys
{
    public const string JwtSigningKey = "dGVzdC1zaWduaW5nLWtleS1mb3ItbWlidXMtdGVzdHM=";
    public const string TotpEncryptionKey = "dGVzdC10b3RwLWtleS1mb3ItbWlidXMtdGVzdHMtMDA=";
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

    public Task<BusMoved[]> JoinLineAsync(Guid lineId, MiBus.Domain.Direction direction, CancellationToken cancellationToken) =>
        Connection.InvokeAsync<BusMoved[]>("JoinLine", lineId, direction, cancellationToken);

    public async Task<BusMoved> NextAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _events.Reader.ReadAsync(timeout.Token);
    }

    public bool HasPending => _events.Reader.TryPeek(out _);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
