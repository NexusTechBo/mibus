using System.Diagnostics;
using MiBus.Application.Common;

namespace MiBus.Worker.Jobs;

public abstract partial class ScheduledJob(TimeProvider timeProvider, ILogger logger) : BackgroundService
{
    protected abstract string Name { get; }

    public abstract Task RunOnceAsync(CancellationToken cancellationToken);

    protected abstract DateTimeOffset NextRun(DateTimeOffset now);

    public static DateTimeOffset Daily(DateTimeOffset now, TimeOnly localTime) => BoliviaTime.NextOccurrence(now, localTime);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunSafelyAsync(stoppingToken);
                var now = timeProvider.GetUtcNow();
                var next = NextRun(now);
                if (next > now)
                {
                    await Task.Delay(next - now, timeProvider, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunSafelyAsync(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await RunOnceAsync(cancellationToken);
            LogCompleted(logger, Name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, exception, Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Tarea {Job} terminada en {ElapsedMs} ms.")]
    private static partial void LogCompleted(ILogger logger, string job, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "La tarea {Job} falló; se reintenta en la próxima ejecución.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string job);
}
