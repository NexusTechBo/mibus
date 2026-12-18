using System.Diagnostics;
using System.Globalization;
using MiBus.LoadSim;

var options = LoadSimOptions.Parse(args);
if (options is null)
{
    Console.Error.WriteLine(LoadSimOptions.Usage);
    return 64;
}

var tokens = options.Tokens is null
    ? []
    : File.ReadLines(options.Tokens)
        .Where(line => !string.IsNullOrWhiteSpace(line))
        .Select(line => line.Split(';'))
        .Select(fields => new DriverToken(fields[0], Guid.Parse(fields[1]), fields[2]))
        .Take(options.Buses)
        .ToList();
if (options.Tokens is not null && tokens.Count == 0)
{
    Console.Error.WriteLine($"El archivo {options.Tokens} no tiene tokens.");
    return 1;
}

using var http = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 256 }) { BaseAddress = options.Api, Timeout = TimeSpan.FromSeconds(30) };
var routes = new RouteCatalog(http);
var stats = new LoadStats();
var listenStats = new ListenStats();
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var buses = new List<SimulatedBus>();
if (tokens.Count > 0)
{
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"Abriendo {tokens.Count} turnos contra {options.Api} (cada {options.Interval.TotalSeconds:0.#} s durante {options.Duration.TotalMinutes:0.#} min)..."));
    buses = [.. tokens.Select((token, index) => new SimulatedBus(
        token,
        options,
        http,
        routes,
        stats,
        seed: index + 1,
        new BusIncidents(
            GoesOffline: Picks(options.OfflineEvery, index, 0),
            Detours: Picks(options.DetourEvery, index, 1),
            Stops: Picks(options.StopEvery, index, 2))))];
    using var gate = new SemaphoreSlim(options.StartConcurrency);
    var starts = buses.Select(async bus =>
    {
        await gate.WaitAsync(cancellation.Token);
        try
        {
            return (Bus: bus, Started: await bus.StartAsync(cancellation.Token));
        }
        finally
        {
            gate.Release();
        }
    });
    buses = [.. (await Task.WhenAll(starts)).Where(result => result.Started).Select(result => result.Bus)];
    Console.WriteLine($"{buses.Count} buses en ruta. Métricas del servidor: dotnet-counters monitor -n MiBus.Api --counters MiBus.Tracking");
}

var listeners = new List<Task>();
if (options.Listen is { } lineId)
{
    Console.WriteLine($"{options.Listeners} pasajeros siguiendo la línea {lineId} ({options.ListenDirection}) por WebSocket...");
    listeners = [.. Enumerable.Range(0, options.Listeners)
        .Select(_ => new PassengerListener(options.Api, lineId, options.ListenDirection, listenStats).RunAsync(cancellation.Token))];
    await Task.Delay(TimeSpan.FromSeconds(2), cancellation.Token);
}

var startedAt = DateTimeOffset.UtcNow;
var clock = Stopwatch.StartNew();
listenStats.StartMeasuring();
cancellation.CancelAfter(options.Duration);
await Task.WhenAll([.. buses.Select(bus => bus.RunAsync(startedAt, cancellation.Token)), .. listeners]);
var elapsed = clock.Elapsed;

if (buses.Count > 0)
{
    Console.WriteLine("Cerrando turnos...");
    foreach (var chunk in buses.Chunk(options.StartConcurrency))
    {
        await Task.WhenAll(chunk.Select(bus => bus.DisposeAsync().AsTask()));
    }

    Console.WriteLine(stats.Summary(elapsed));
}

if (options.Listen is not null)
{
    Console.WriteLine(listenStats.Summary(options.Listeners, elapsed));
}

return 0;

static bool Picks(int every, int index, int shift) => every > 0 && index % every == shift % every;
