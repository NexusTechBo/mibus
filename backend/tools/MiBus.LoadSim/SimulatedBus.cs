using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace MiBus.LoadSim;

internal sealed class SimulatedBus(
    DriverToken token,
    LoadSimOptions options,
    HttpClient http,
    RouteCatalog routes,
    LoadStats stats,
    int seed,
    bool goesOffline) : IAsyncDisposable
{
    private const double SpeedKmh = 20;
    private const double NoiseM = 5;
    private const int MaxBatch = 500;

    private readonly Random _random = new(seed);
    private readonly List<PositionDto> _queue = [];
    private readonly Guid _sessionId = Guid.NewGuid();
    private HubConnection? _connection;
    private RouteWalker? _route;
    private Guid? _shiftId;
    private double _distanceM;
    private long _seq;

    public async Task<bool> StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var assignment = await SendAsync<Assignment>(HttpMethod.Get, "/driver/me/assignment", null, cancellationToken);
            if (assignment?.ActiveShift is { } active)
            {
                await SendAsync<object>(HttpMethod.Post, $"/driver/shifts/{active.Id}/end", new { }, cancellationToken);
            }

            var shift = await SendAsync<StartedShift>(
                HttpMethod.Post,
                "/driver/shifts",
                new { busId = token.BusId, direction = "Outbound", takeover = true },
                cancellationToken) ?? throw new InvalidOperationException("La API no devolvió el turno.");
            _shiftId = shift.Id;
            _route = await routes.GetAsync(shift.Line.Id, cancellationToken);
            _distanceM = _random.NextDouble() * _route.LengthM;
            _connection = new HubConnectionBuilder()
                .WithUrl(new Uri(options.Api, "/hubs/tracking"), connection =>
                {
                    connection.AccessTokenProvider = () => Task.FromResult<string?>(token.Jwt);
                    connection.Transports = HttpTransportType.WebSockets;
                    connection.SkipNegotiation = true;
                })
                .Build();
            await _connection.StartAsync(cancellationToken);
            stats.Started();
            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            stats.FailedStart(exception.GetType().Name + ": " + Shorten(exception.Message));
            return false;
        }
    }

    public async Task RunAsync(DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        var offlineFrom = DateTimeOffset.MaxValue;
        var offlineTo = DateTimeOffset.MaxValue;
        if (goesOffline)
        {
            var latest = Math.Max(options.Interval.TotalSeconds, (options.Duration - options.OfflineFor - options.Interval).TotalSeconds);
            offlineFrom = startedAt + TimeSpan.FromSeconds(options.Interval.TotalSeconds + (_random.NextDouble() * (latest - options.Interval.TotalSeconds)));
            offlineTo = offlineFrom + options.OfflineFor;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(_random.NextDouble() * options.Interval.TotalMilliseconds), cancellationToken);
            using var timer = new PeriodicTimer(options.Interval);
            do
            {
                var now = DateTimeOffset.UtcNow;
                _queue.Add(NextPosition(now));
                if (now >= offlineFrom && now < offlineTo)
                {
                    continue;
                }

                await FlushAsync(cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        if (_shiftId is { } shiftId)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await SendAsync<object>(HttpMethod.Post, $"/driver/shifts/{shiftId}/end", new { }, timeout.Token);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                stats.Error("end: " + exception.GetType().Name);
            }
        }
    }

    private PositionDto NextPosition(DateTimeOffset now)
    {
        _distanceM += SpeedKmh / 3.6 * options.Interval.TotalSeconds;
        var (lat, lng, heading) = _route!.At(_distanceM, _random, NoiseM);
        return new PositionDto(++_seq, lat, lng, 5 + (_random.NextDouble() * 5), now, SpeedKmh, Math.Round(heading, 1));
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        if (_connection is null)
        {
            return;
        }

        try
        {
            if (_connection.State == HubConnectionState.Disconnected)
            {
                await _connection.StartAsync(cancellationToken);
            }

            var batch = _queue.Take(MaxBatch).ToList();
            var started = Stopwatch.GetTimestamp();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var result = await _connection.InvokeAsync<PositionBatchResult>("SendPositions", new PositionBatch(_sessionId, batch), timeout.Token);
            stats.Confirmed(batch.Count, result, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            _queue.RemoveAll(position => position.Seq <= result.LastSeq);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            stats.Error("send: " + exception.GetType().Name + ": " + Shorten(exception.Message));
        }
    }

    private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Jwt);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"{method} {path} → {(int)response.StatusCode} {Shorten(detail)}");
        }

        return typeof(T) == typeof(object) || response.Content.Headers.ContentLength == 0
            ? default
            : await response.Content.ReadFromJsonAsync<T>(cancellationToken);
    }

    private static string Shorten(string text) => text.Length <= 120 ? text : text[..120];
}
