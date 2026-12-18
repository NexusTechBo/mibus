using System.Globalization;

namespace MiBus.LoadSim;

internal sealed record LoadSimOptions(
    Uri Api,
    string? Tokens,
    int Buses,
    TimeSpan Interval,
    TimeSpan Duration,
    int OfflineEvery,
    TimeSpan OfflineFor,
    int DetourEvery,
    TimeSpan DetourFor,
    int StopEvery,
    TimeSpan StopFor,
    int StartConcurrency,
    Guid? Listen,
    string ListenDirection,
    int Listeners)
{
    public const string Usage = """
        Uso: dotnet run --project backend/tools/MiBus.LoadSim -c Release -- --tokens <archivo> [opciones]
             dotnet run --project backend/tools/MiBus.LoadSim -c Release -- --listen <lineId> [--tokens <archivo>] [opciones]
          --api <url>              API (por defecto http://localhost:5080)
          --tokens <archivo>       líneas ci;busId;jwt (dev-driver-token --all --out); obligatorio sin --listen
          --listen <lineId>        conexiones anónimas que llaman JoinLine y miden bytes y mensajes del WebSocket
          --listen-dir <sentido>   Outbound o Inbound (por defecto Outbound)
          --listeners <n>          cuántos pasajeros simular con --listen, 1 o más (por defecto 5)
          --buses <n>              cuántos buses simular (por defecto, todos los del archivo)
          --interval <dur>         cada cuánto envía cada bus (por defecto 5s)
          --duration <dur>         duración de la corrida (por defecto 15m)
          --offline-every <n>      1 de cada n buses pierde la señal una vez (0 = nunca; por defecto 20 = 5 %)
          --offline-for <dur>      cuánto dura el corte de señal (por defecto 2m)
          --detour-every <n>       1 de cada n buses se sale de la ruta una vez, a 800 m (0 = nunca, por defecto)
          --detour-for <dur>       cuánto dura el desvío (por defecto 5m)
          --stop-every <n>         1 de cada n buses se detiene una vez en mitad del recorrido (0 = nunca, por defecto)
          --stop-for <dur>         cuánto dura la parada (por defecto 12m)
          --start-concurrency <n>  turnos que se abren en paralelo al empezar (por defecto 20)
        Duraciones: 500ms, 5s, 2m, 1h.
        """;

    public static LoadSimOptions? Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                return null;
            }

            values[args[i][2..]] = args[i + 1];
        }

        var tokens = values.GetValueOrDefault("tokens");
        var listen = values.GetValueOrDefault("listen");
        if (args.Length % 2 != 0 || (tokens is null && listen is null))
        {
            return null;
        }

        var listenDirection = values.GetValueOrDefault("listen-dir", "Outbound");
        if (listenDirection is not ("Outbound" or "Inbound"))
        {
            return null;
        }

        try
        {
            var options = new LoadSimOptions(
                new Uri(values.GetValueOrDefault("api", "http://localhost:5080")),
                tokens,
                values.TryGetValue("buses", out var buses) ? int.Parse(buses, CultureInfo.InvariantCulture) : int.MaxValue,
                ParseDuration(values.GetValueOrDefault("interval", "5s")),
                ParseDuration(values.GetValueOrDefault("duration", "15m")),
                int.Parse(values.GetValueOrDefault("offline-every", "20"), CultureInfo.InvariantCulture),
                ParseDuration(values.GetValueOrDefault("offline-for", "2m")),
                int.Parse(values.GetValueOrDefault("detour-every", "0"), CultureInfo.InvariantCulture),
                ParseDuration(values.GetValueOrDefault("detour-for", "5m")),
                int.Parse(values.GetValueOrDefault("stop-every", "0"), CultureInfo.InvariantCulture),
                ParseDuration(values.GetValueOrDefault("stop-for", "12m")),
                int.Parse(values.GetValueOrDefault("start-concurrency", "20"), CultureInfo.InvariantCulture),
                listen is null ? null : Guid.Parse(listen),
                listenDirection,
                int.Parse(values.GetValueOrDefault("listeners", "5"), CultureInfo.InvariantCulture));
            return options.Listeners >= 1
                && options.Interval > TimeSpan.Zero
                && options.Duration > TimeSpan.Zero
                && options is { OfflineEvery: >= 0, DetourEvery: >= 0, StopEvery: >= 0 }
                && options.DetourFor > TimeSpan.Zero
                && options.StopFor > TimeSpan.Zero
                ? options
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static TimeSpan ParseDuration(string value)
    {
        var (number, unit) = value.EndsWith("ms", StringComparison.Ordinal)
            ? (value[..^2], "ms")
            : (value[..^1], value[^1..]);
        var amount = double.Parse(number, CultureInfo.InvariantCulture);
        return unit switch
        {
            "ms" => TimeSpan.FromMilliseconds(amount),
            "s" => TimeSpan.FromSeconds(amount),
            "m" => TimeSpan.FromMinutes(amount),
            "h" => TimeSpan.FromHours(amount),
            _ => throw new FormatException($"Duración inválida: {value}"),
        };
    }
}
