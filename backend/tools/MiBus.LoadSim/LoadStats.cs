using System.Collections.Concurrent;
using System.Globalization;

namespace MiBus.LoadSim;

internal sealed class LoadStats
{
    private readonly ConcurrentQueue<double> _latencies = new();
    private readonly ConcurrentDictionary<string, int> _errors = new(StringComparer.Ordinal);
    private long _batches;
    private long _sent;
    private long _accepted;
    private long _duplicates;
    private long _rejected;
    private int _started;
    private int _failedStarts;
    private long _tripSwitches;

    public void Started() => Interlocked.Increment(ref _started);

    public void TripSwitched() => Interlocked.Increment(ref _tripSwitches);

    public void FailedStart(string reason)
    {
        Interlocked.Increment(ref _failedStarts);
        Error("start: " + reason);
    }

    public void Confirmed(int sent, PositionBatchResult result, double latencyMs)
    {
        Interlocked.Increment(ref _batches);
        Interlocked.Add(ref _sent, sent);
        Interlocked.Add(ref _accepted, result.Accepted);
        Interlocked.Add(ref _duplicates, result.Duplicates);
        Interlocked.Add(ref _rejected, result.Rejected);
        _latencies.Enqueue(latencyMs);
    }

    public void Error(string kind) => _errors.AddOrUpdate(kind, 1, (_, count) => count + 1);

    public string Summary(TimeSpan elapsed)
    {
        var latencies = _latencies.ToArray();
        Array.Sort(latencies);
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"Buses iniciados: {_started} (fallaron {_failedStarts})"),
            string.Create(CultureInfo.InvariantCulture, $"Duración: {elapsed.TotalMinutes:0.0} min"),
            string.Create(CultureInfo.InvariantCulture, $"Lotes confirmados: {_batches} ({_batches / Math.Max(1, elapsed.TotalSeconds):0.0}/s)"),
            string.Create(CultureInfo.InvariantCulture, $"Cambios de sentido al llegar al final de la ruta: {_tripSwitches}"),
            string.Create(CultureInfo.InvariantCulture, $"Posiciones enviadas: {_sent} · aceptadas: {_accepted} · duplicadas: {_duplicates} · rechazadas: {_rejected}"),
            string.Create(
                CultureInfo.InvariantCulture,
                $"SendPositions (ms): p50 {Percentile(latencies, 0.50):0.0} · p95 {Percentile(latencies, 0.95):0.0} · p99 {Percentile(latencies, 0.99):0.0} · máx {(latencies.Length == 0 ? 0 : latencies[^1]):0.0}"),
        };
        lines.Add(_errors.IsEmpty ? "Errores: 0" : "Errores:");
        lines.AddRange(_errors.OrderByDescending(e => e.Value).Select(e => string.Create(CultureInfo.InvariantCulture, $"  {e.Value} × {e.Key}")));
        return string.Join(Environment.NewLine, lines);
    }

    private static double Percentile(double[] sorted, double percentile) =>
        sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(percentile * sorted.Length) - 1)];
}
