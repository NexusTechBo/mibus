using System.Globalization;

namespace MiBus.LoadSim;

internal sealed record LoadSimOptions(
    Uri Api,
    string Tokens,
    int Buses,
    TimeSpan Interval,
    TimeSpan Duration,
    int OfflineEvery,
    TimeSpan OfflineFor,
    int StartConcurrency)
{
    public const string Usage = """
        Uso: dotnet run --project backend/tools/MiBus.LoadSim -c Release -- --tokens <archivo> [opciones]
          --api <url>              API (por defecto http://localhost:5080)
          --tokens <archivo>       líneas ci;busId;jwt (dev-driver-token --all --out)
          --buses <n>              cuántos buses simular (por defecto, todos los del archivo)
          --interval <dur>         cada cuánto envía cada bus (por defecto 5s)
          --duration <dur>         duración de la corrida (por defecto 15m)
          --offline-every <n>      1 de cada n buses pierde la señal una vez (0 = nunca; por defecto 20 = 5 %)
          --offline-for <dur>      cuánto dura el corte de señal (por defecto 2m)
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

        if (args.Length % 2 != 0 || !values.TryGetValue("tokens", out var tokens))
        {
            return null;
        }

        try
        {
            return new LoadSimOptions(
                new Uri(values.GetValueOrDefault("api", "http://localhost:5080")),
                tokens,
                values.TryGetValue("buses", out var buses) ? int.Parse(buses, CultureInfo.InvariantCulture) : int.MaxValue,
                ParseDuration(values.GetValueOrDefault("interval", "5s")),
                ParseDuration(values.GetValueOrDefault("duration", "15m")),
                int.Parse(values.GetValueOrDefault("offline-every", "20"), CultureInfo.InvariantCulture),
                ParseDuration(values.GetValueOrDefault("offline-for", "2m")),
                int.Parse(values.GetValueOrDefault("start-concurrency", "20"), CultureInfo.InvariantCulture));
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
