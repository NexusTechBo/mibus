using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace MiBus.LoadSim;

internal sealed record BusIncidents(bool GoesOffline, bool Detours, bool Stops);

internal sealed class SimulatedBus(
    DriverToken token,
    LoadSimOptions options,
    HttpClient http,
    RouteCatalog routes,
    LoadStats stats,
    int seed,
    BusIncidents incidents) : IAsyncDisposable
{
    private const double SpeedKmh = 20;
    private const double NoiseM = 5;
    private const double DetourOffsetM = 800;
    private const double TerminalMarginM = 600;
    private const int MaxBatch = 500;

    private readonly Random _random = new(seed);
    private readonly List<PositionDto> _queue = [];
    private readonly Guid _sessionId = Guid.NewGuid();
    private HubConnection? _connection;
    private TripProgress? _trip;
    private Guid? _shiftId;
    private long _seq;
    private Window _detour = Window.Never;
    private Window _stop = Window.Never;
    private DateTimeOffset? _stoppedUntil;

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
                new { busId = token.BusId, direction = LineRoutes.Outbound, takeover = true },
                cancellationToken) ?? throw new InvalidOperationException("La API no devolvió el turno.");
            _shiftId = shift.Id;
            var line = await routes.GetAsync(shift.Line.Id, cancellationToken);
            _trip = new TripProgress(line, LineRoutes.Outbound, _random.NextDouble() * line.For(LineRoutes.Outbound).LengthM);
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
        var offline = incidents.GoesOffline ? RandomWindow(startedAt, options.OfflineFor) : Window.Never;
        _detour = incidents.Detours ? RandomWindow(startedAt, options.DetourFor) : Window.Never;
        _stop = incidents.Stops ? RandomWindow(startedAt, options.StopFor) : Window.Never;

        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(_random.NextDouble() * options.Interval.TotalMilliseconds), cancellationToken);
            using var timer = new PeriodicTimer(options.Interval);
            do
            {
                var now = DateTimeOffset.UtcNow;
                if (_trip!.AtTerminal && !offline.Contains(now))
                {
                    await SwitchDirectionAsync(cancellationToken);
                }

                _queue.Add(NextPosition(now));
                if (offline.Contains(now))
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
        var stopped = IsStopped(now) || _trip!.AtTerminal;
        if (!stopped)
        {
            _trip!.Advance(SpeedKmh / 3.6 * options.Interval.TotalSeconds);
        }

        var offsetM = _detour.Contains(now) ? DetourOffsetM : 0;
        var (lat, lng, heading) = _trip!.Route.At(_trip.DistanceM, _random, stopped ? 1 : NoiseM, offsetM);
        return new PositionDto(++_seq, lat, lng, 5 + (_random.NextDouble() * 5), now, stopped ? 0 : SpeedKmh, Math.Round(heading, 1));
    }

    private bool IsStopped(DateTimeOffset now)
    {
        if (_stoppedUntil is { } until)
        {
            return now < until;
        }

        if (!_stop.Contains(now) || !_trip!.Route.IsMidRoute(_trip.DistanceM, TerminalMarginM))
        {
            return false;
        }

        _stoppedUntil = now + options.StopFor;
        return true;
    }

    private Window RandomWindow(DateTimeOffset startedAt, TimeSpan length)
    {
        var earliest = options.Interval.TotalSeconds;
        var latest = Math.Max(earliest, (options.Duration - length - options.Interval).TotalSeconds);
        var from = startedAt + TimeSpan.FromSeconds(earliest + (_random.NextDouble() * (latest - earliest)));
        return new Window(from, from + length);
    }

    private readonly record struct Window(DateTimeOffset From, DateTimeOffset To)
    {
        public static Window Never => new(DateTimeOffset.MaxValue, DateTimeOffset.MaxValue);

        public bool Contains(DateTimeOffset at) => at >= From && at < To;
    }

    private async Task SwitchDirectionAsync(CancellationToken cancellationToken)
    {
        await FlushAsync(cancellationToken);
        if (_queue.Count > 0 || _shiftId is not { } shiftId)
        {
            return;
        }

        try
        {
            await SendAsync<object>(
                HttpMethod.Post,
                $"/driver/shifts/{shiftId}/trips/switch-direction",
                new { direction = _trip!.NextDirection },
                cancellationToken);
            _trip.StartNextTrip();
            stats.TripSwitched();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            stats.Error("switch-direction: " + exception.GetType().Name + ": " + Shorten(exception.Message));
        }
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
