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

/// <summary>
/// Api en memoria (TestServer) para las pruebas de tiempo real. Se crea una por prueba porque el estado
/// vivo y el registro de duplicados son singletons en memoria. No necesita Postgres.
/// </summary>
/// <param name="environment">Entorno de la Api.</param>
/// <param name="settings">Configuración adicional (visible desde el arranque).</param>
/// <param name="remoteIpAddress">IP remota simulada de cada petición (Kestrel la pone; el TestServer no).</param>
/// <param name="configureTestServices">Reemplazo de servicios para casos especiales.</param>
internal sealed class TrackingApiFactory(
    string environment = "Development",
    IReadOnlyDictionary<string, string>? settings = null,
    IPAddress? remoteIpAddress = null,
    Action<IServiceCollection>? configureTestServices = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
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

    /// <summary>
    /// Conexión al hub a través del TestServer. Se usa LongPolling: el TestServer no expone WebSockets
    /// por <c>HttpMessageHandler</c>. La negociación no se omite.
    /// </summary>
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

    /// <summary>Conexión anónima ya iniciada que acumula los <c>BusMoved</c> recibidos.</summary>
    public async Task<BusMovedReceiver> StartReceiverAsync(CancellationToken cancellationToken)
    {
        var receiver = new BusMovedReceiver(CreateHubConnection());
        await receiver.Connection.StartAsync(cancellationToken);
        return receiver;
    }
}

/// <summary>Receptor de <c>BusMoved</c> sobre una conexión al hub.</summary>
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

    /// <summary>
    /// Espera el siguiente evento. Los mensajes a una misma conexión llegan en orden, así que para probar
    /// que un evento NO llegó se envía después uno "centinela" que sí debe llegar y se verifica que sea el primero.
    /// </summary>
    public async Task<BusMoved> NextAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _events.Reader.ReadAsync(timeout.Token);
    }

    public bool HasPending => _events.Reader.TryPeek(out _);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
