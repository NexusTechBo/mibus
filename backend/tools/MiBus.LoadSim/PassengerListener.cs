using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace MiBus.LoadSim;

internal sealed class PassengerListener(Uri api, Guid lineId, string direction, ListenStats stats)
{
    private const byte RecordSeparator = 0x1e;
    private static readonly TimeSpan PingEvery = TimeSpan.FromSeconds(15);
    private static readonly byte[] Ping = Encoding.UTF8.GetBytes("{\"type\":6}\u001e");

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var socket = new ClientWebSocket();
        var hub = new UriBuilder(new Uri(api, "/hubs/tracking")) { Scheme = api.Scheme == Uri.UriSchemeHttps ? "wss" : "ws" }.Uri;
        try
        {
            await socket.ConnectAsync(hub, cancellationToken);
            await SendAsync(socket, Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"), cancellationToken);
            await SendAsync(
                socket,
                Encoding.UTF8.GetBytes(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{{\"type\":1,\"invocationId\":\"1\",\"target\":\"JoinLine\",\"arguments\":[\"{lineId}\",\"{direction}\"]}}\u001e")),
                cancellationToken);
            using var pinger = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var pings = PingAsync(socket, pinger.Token);
            await ReceiveAsync(socket, cancellationToken);
            await pinger.CancelAsync();
            await pings;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is WebSocketException or InvalidOperationException)
        {
            stats.Error(exception.GetType().Name + ": " + exception.Message);
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        var frame = new ArrayBufferWriter<byte>();
        while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                stats.Error("El servidor cerró el WebSocket: " + result.CloseStatusDescription);
                return;
            }

            frame.Write(buffer.AsSpan(0, result.Count));
            if (!result.EndOfMessage)
            {
                continue;
            }

            var payload = frame.WrittenSpan;
            stats.Frame(ServerHeaderBytes(payload.Length));
            var start = 0;
            for (var i = 0; i < payload.Length; i++)
            {
                if (payload[i] == RecordSeparator)
                {
                    stats.Record(Classify(payload[start..i]), i - start + 1);
                    start = i + 1;
                }
            }

            frame.Clear();
        }
    }

    private async Task PingAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(PingEvery);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await SendAsync(socket, Ping, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException)
        {
        }
    }

    private async Task SendAsync(ClientWebSocket socket, byte[] message, CancellationToken cancellationToken)
    {
        await socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        stats.Sent(message.Length + ClientHeaderBytes(message.Length));
    }

    private static string Classify(ReadOnlySpan<byte> record)
    {
        try
        {
            var reader = new Utf8JsonReader(record);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var type))
            {
                return "handshake";
            }

            return type.GetInt32() switch
            {
                1 => root.TryGetProperty("target", out var target) ? target.GetString() ?? "invocation" : "invocation",
                3 => "JoinLine (foto)",
                6 => "ping",
                7 => "close",
                var other => "type " + other.ToString(CultureInfo.InvariantCulture),
            };
        }
        catch (JsonException)
        {
            return "desconocido";
        }
    }

    private static int ServerHeaderBytes(int payloadLength) => payloadLength switch
    {
        < 126 => 2,
        <= ushort.MaxValue => 4,
        _ => 10,
    };

    private static int ClientHeaderBytes(int payloadLength) => ServerHeaderBytes(payloadLength) + 4;
}

internal sealed class ListenStats
{
    private readonly ConcurrentDictionary<string, (long Count, long Bytes)> _records = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<long, long> _bytesByMinute = new();
    private readonly ConcurrentDictionary<string, int> _errors = new(StringComparer.Ordinal);
    private long _frames;
    private long _headerBytes;
    private long _sentBytes;
    private long _measureFromTicks = long.MaxValue;

    public void StartMeasuring() => Interlocked.Exchange(ref _measureFromTicks, DateTimeOffset.UtcNow.UtcTicks);

    public void Frame(int headerBytes)
    {
        if (!IsMeasuring(out var minute))
        {
            return;
        }

        Interlocked.Increment(ref _frames);
        Interlocked.Add(ref _headerBytes, headerBytes);
        _bytesByMinute.AddOrUpdate(minute, headerBytes, (_, total) => total + headerBytes);
    }

    public void Record(string kind, int bytes)
    {
        if (!IsMeasuring(out var minute))
        {
            return;
        }

        _records.AddOrUpdate(kind, (1, bytes), (_, current) => (current.Count + 1, current.Bytes + bytes));
        _bytesByMinute.AddOrUpdate(minute, bytes, (_, total) => total + bytes);
    }

    public void Sent(int bytes)
    {
        if (IsMeasuring(out _))
        {
            Interlocked.Add(ref _sentBytes, bytes);
        }
    }

    public void Error(string kind) => _errors.AddOrUpdate(kind, 1, (_, count) => count + 1);

    public string Summary(int listeners, TimeSpan elapsed)
    {
        var minutes = Math.Max(elapsed.TotalMinutes, 1.0 / 60);
        var received = _records.Values.Sum(r => r.Bytes) + _headerBytes;
        var perListenerPerMinute = received / (double)listeners / minutes;
        var sentPerListenerPerMinute = _sentBytes / (double)listeners / minutes;
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"Oyentes: {listeners} · medición: {elapsed.TotalMinutes:0.0} min"),
            string.Create(
                CultureInfo.InvariantCulture,
                $"Recibido por pasajero: {perListenerPerMinute / 1000:0.0} KB/min → {perListenerPerMinute * 60 / 1_000_000:0.00} MB/h (tramas WebSocket con cabecera, sin TLS/TCP)"),
            string.Create(
                CultureInfo.InvariantCulture,
                $"Enviado por pasajero (pings): {sentPerListenerPerMinute / 1000:0.00} KB/min → {sentPerListenerPerMinute * 60 / 1_000_000:0.000} MB/h"),
            string.Create(CultureInfo.InvariantCulture, $"Tramas por pasajero: {_frames / (double)listeners / minutes:0.0}/min"),
        };
        foreach (var (kind, (count, bytes)) in _records.OrderByDescending(r => r.Value.Bytes))
        {
            lines.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"  {kind}: {count / (double)listeners / minutes:0.0} msg/min por pasajero · {bytes / (double)Math.Max(1, count):0} B por mensaje"));
        }

        var buckets = _bytesByMinute.OrderBy(b => b.Key).Select(b => (b.Value / (double)listeners / 1000).ToString("0.0", CultureInfo.InvariantCulture));
        lines.Add("KB por minuto (por pasajero): " + string.Join(" · ", buckets));
        lines.Add(_errors.IsEmpty ? "Errores: 0" : "Errores:");
        lines.AddRange(_errors.OrderByDescending(e => e.Value).Select(e => string.Create(CultureInfo.InvariantCulture, $"  {e.Value} × {e.Key}")));
        return string.Join(Environment.NewLine, lines);
    }

    private bool IsMeasuring(out long minute)
    {
        var from = Interlocked.Read(ref _measureFromTicks);
        var now = DateTimeOffset.UtcNow.UtcTicks;
        minute = (now - from) / TimeSpan.TicksPerMinute;
        return now >= from;
    }
}
