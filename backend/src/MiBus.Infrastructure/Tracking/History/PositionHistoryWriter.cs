using System.Diagnostics;
using System.Threading.Channels;
using MiBus.Application.Tracking;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MiBus.Infrastructure.Tracking.History;

public sealed class PositionHistoryOptions
{
    public const string Section = "Tracking:History";

    public int ChannelCapacity { get; set; } = 100_000;

    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromSeconds(1);

    public int MaxRowsPerFlush { get; set; } = 2000;

    public TimeSpan ShutdownDrainTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan MinRetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan DegradedAfterFailing { get; set; } = TimeSpan.FromSeconds(60);

    public double DegradedChannelRatio { get; set; } = 0.8;

    public int NonTransientRetries { get; set; } = 3;

    public bool IsValid =>
        ChannelCapacity > 0
        && FlushInterval > TimeSpan.Zero
        && MaxRowsPerFlush > 0
        && ShutdownDrainTimeout > TimeSpan.Zero
        && MinRetryDelay > TimeSpan.Zero
        && MaxRetryDelay >= MinRetryDelay
        && DegradedAfterFailing > TimeSpan.Zero
        && DegradedChannelRatio is > 0 and <= 1
        && NonTransientRetries >= 0;
}

public sealed partial class PositionHistoryWriter : BackgroundService, IPositionIngestionObserver
{
    private static readonly TimeSpan ErrorLogInterval = TimeSpan.FromSeconds(30);

    private readonly Channel<PositionRow> _channel;
    private readonly IPositionRowStore _store;
    private readonly PositionHistoryOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PositionHistoryWriter> _logger;
    private long _pending;
    private long _failingSinceTicks;
    private long _lastFailureLogTicks;
    private long _lastRejectionLogTicks;

    internal PositionHistoryWriter(
        IPositionRowStore store,
        PositionHistoryOptions options,
        TimeProvider timeProvider,
        ILogger<PositionHistoryWriter> logger)
    {
        _store = store;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _channel = Channel.CreateBounded<PositionRow>(
            new BoundedChannelOptions(options.ChannelCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
            },
            _ =>
            {
                TrackingMetrics.PositionsDropped.Add(1);
                TrackingMetrics.PositionsChannelDepth.Add(-1);
            });
    }

    public int Capacity => _options.ChannelCapacity;

    public int Queued => _channel.Reader.Count;

    public long Pending => Queued + Interlocked.Read(ref _pending);

    public DateTimeOffset? FailingSince
    {
        get
        {
            var ticks = Interlocked.Read(ref _failingSinceTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    public bool IsDegraded(DateTimeOffset now) =>
        Pending > _options.DegradedChannelRatio * _options.ChannelCapacity
        || (FailingSince is { } since && now - since > _options.DegradedAfterFailing);

    public void OnBatchProcessed(ProcessedBatch batch)
    {
        foreach (var row in PositionRow.From(batch))
        {
            if (_channel.Writer.TryWrite(row))
            {
                TrackingMetrics.PositionsChannelDepth.Add(1);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var buffer = new List<PositionRow>(Math.Min(_options.MaxRowsPerFlush, _options.ChannelCapacity));
        try
        {
            while (await _channel.Reader.WaitToReadAsync(stoppingToken))
            {
                if (_channel.Reader.Count < _options.MaxRowsPerFlush)
                {
                    await Task.Delay(_options.FlushInterval, _timeProvider, stoppingToken);
                }

                Take(buffer);
                await FlushWithRetryAsync(buffer, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        await DrainAsync(buffer);
    }

    private async Task FlushWithRetryAsync(List<PositionRow> buffer, CancellationToken cancellationToken)
    {
        var delay = _options.MinRetryDelay;
        var nonTransientFailures = 0;
        while (true)
        {
            try
            {
                await FlushAsync(buffer, rowByRow: nonTransientFailures >= _options.NonTransientRetries, cancellationToken);
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                if (exception is PostgresException postgres && !PositionWriteErrors.IsTransient(postgres))
                {
                    nonTransientFailures++;
                }

                MarkFailing();
                if (ShouldLog(ref _lastFailureLogTicks))
                {
                    LogFlushFailed(_logger, exception, buffer.Count, Pending, delay.TotalSeconds);
                }

                await Task.Delay(delay, _timeProvider, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
        }
    }

    private async Task FlushAsync(List<PositionRow> buffer, bool rowByRow, CancellationToken cancellationToken)
    {
        if (buffer.Count == 0)
        {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        int written;
        if (rowByRow)
        {
            written = await InsertEachAsync(buffer, cancellationToken);
        }
        else
        {
            try
            {
                written = await _store.InsertAsync(buffer, cancellationToken);
            }
            catch (PostgresException exception) when (PositionWriteErrors.IsRowError(exception))
            {
                written = await InsertEachAsync(buffer, cancellationToken);
            }
        }

        TrackingMetrics.PositionsWritten.Add(written);
        TrackingMetrics.PositionsFlushDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        Interlocked.Exchange(ref _failingSinceTicks, 0);
        Interlocked.Add(ref _pending, -buffer.Count);
        buffer.Clear();
    }

    private async Task<int> InsertEachAsync(List<PositionRow> buffer, CancellationToken cancellationToken)
    {
        var result = await _store.InsertEachAsync(buffer, cancellationToken);
        if (result.Rejected > 0)
        {
            TrackingMetrics.PositionsRejected.Add(result.Rejected);
            if (ShouldLog(ref _lastRejectionLogTicks))
            {
                LogRowsRejected(_logger, result.FirstError, result.Rejected, buffer.Count);
            }
        }

        return result.Written;
    }

    private async Task DrainAsync(List<PositionRow> buffer)
    {
        using var timeout = new CancellationTokenSource(_options.ShutdownDrainTimeout);
        try
        {
            do
            {
                Take(buffer);
                await FlushAsync(buffer, rowByRow: false, timeout.Token);
            }
            while (_channel.Reader.Count > 0);
        }
        catch (Exception exception)
        {
            LogDrainFailed(_logger, exception, Pending);
        }
    }

    private void Take(List<PositionRow> buffer)
    {
        var taken = 0;
        while (buffer.Count < _options.MaxRowsPerFlush && _channel.Reader.TryRead(out var row))
        {
            buffer.Add(row);
            taken++;
        }

        if (taken > 0)
        {
            Interlocked.Add(ref _pending, taken);
            TrackingMetrics.PositionsChannelDepth.Add(-taken);
        }
    }

    private void MarkFailing() =>
        Interlocked.CompareExchange(ref _failingSinceTicks, _timeProvider.GetUtcNow().UtcTicks, 0);

    private bool ShouldLog(ref long lastTicks)
    {
        var now = _timeProvider.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref lastTicks);
        return now - last >= ErrorLogInterval.Ticks && Interlocked.CompareExchange(ref lastTicks, now, last) == last;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "No se pudo guardar un lote de {Count} posiciones en el historial ({Pending} en espera); se reintenta en {DelaySeconds} s.")]
    private static partial void LogFlushFailed(ILogger logger, Exception exception, int count, long pending, double delaySeconds);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "La base rechazó {Rejected} de {Count} posiciones del historial; se descartan.")]
    private static partial void LogRowsRejected(ILogger logger, Exception? exception, int rejected, int count);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Al detenerse no se pudieron guardar {Pending} posiciones del historial; se pierden.")]
    private static partial void LogDrainFailed(ILogger logger, Exception exception, long pending);
}
