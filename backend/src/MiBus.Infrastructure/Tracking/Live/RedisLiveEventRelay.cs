using System.Text.Json;
using System.Text.Json.Serialization;
using MiBus.Application.Tracking.Live;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MiBus.Infrastructure.Tracking.Live;

internal static class LiveEventChannel
{
    public static readonly TimeSpan ClaimTtl = TimeSpan.FromSeconds(60);

    public static readonly JsonSerializerOptions Json = CreateJson();

    public static RedisChannel Channel(string prefix) => RedisChannel.Literal(prefix + "events");

    public static RedisKey ClaimKey(string prefix, Guid eventId) => $"{prefix}relay:{eventId:D}";

    private static JsonSerializerOptions CreateJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}

public sealed partial class RedisLiveEventRelay(RedisConnection connection, ILogger<RedisLiveEventRelay> logger) : ILiveEventRelay
{
    public async Task<bool> PublishShiftClosedAsync(ShiftClosedRelay message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        try
        {
            var multiplexer = await connection.GetAsync().WaitAsync(cancellationToken);
            if (multiplexer is null)
            {
                return false;
            }

            var payload = JsonSerializer.Serialize(message, LiveEventChannel.Json);
            await multiplexer.GetSubscriber().PublishAsync(LiveEventChannel.Channel(connection.KeyPrefix), payload);
            return true;
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogPublishFailed(logger, exception, message.ShiftId);
            return false;
        }
    }

    public async Task<bool> TryClaimAsync(Guid eventId, CancellationToken cancellationToken)
    {
        try
        {
            var database = await connection.GetDatabaseAsync().WaitAsync(cancellationToken);
            return database is not null
                && await database.StringSetAsync(
                    LiveEventChannel.ClaimKey(connection.KeyPrefix, eventId),
                    "1",
                    LiveEventChannel.ClaimTtl,
                    When.NotExists);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogClaimFailed(logger, exception, eventId);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo avisar por Redis el cierre del turno {ShiftId}.")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid shiftId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo reclamar en Redis el aviso {EventId}.")]
    private static partial void LogClaimFailed(ILogger logger, Exception exception, Guid eventId);
}

public sealed partial class LiveEventRelaySubscriber(
    RedisConnection connection,
    IShiftLiveEvents events,
    TimeProvider timeProvider,
    ILogger<LiveEventRelaySubscriber> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    public bool IsSubscribed { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!connection.IsConfigured)
        {
            return;
        }

        ChannelMessageQueue? queue = null;
        try
        {
            while (queue is null)
            {
                queue = await TrySubscribeAsync(stoppingToken);
                if (queue is null)
                {
                    await Task.Delay(RetryDelay, timeProvider, stoppingToken);
                }
            }

            queue.OnMessage(HandleAsync);
            IsSubscribed = true;
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            IsSubscribed = false;
            if (queue is not null)
            {
                try
                {
                    await queue.UnsubscribeAsync();
                }
                catch (Exception exception) when (RedisFailures.IsTransient(exception))
                {
                    LogUnsubscribeFailed(logger, exception);
                }
            }
        }
    }

    private async Task<ChannelMessageQueue?> TrySubscribeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var multiplexer = await connection.GetAsync().WaitAsync(cancellationToken);
            return multiplexer is null
                ? null
                : await multiplexer.GetSubscriber().SubscribeAsync(LiveEventChannel.Channel(connection.KeyPrefix));
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogSubscribeFailed(logger, exception);
            return null;
        }
    }

    private async Task HandleAsync(ChannelMessage message)
    {
        try
        {
            var relay = JsonSerializer.Deserialize<ShiftClosedRelay>(message.Message.ToString(), LiveEventChannel.Json);
            if (relay is not null)
            {
                await events.ShiftClosedElsewhereAsync(relay);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogHandleFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo suscribir al canal de avisos del Worker en Redis; se reintenta en 5 s.")]
    private static partial void LogSubscribeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo cancelar la suscripción al canal de avisos del Worker.")]
    private static partial void LogUnsubscribeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo procesar un aviso del Worker.")]
    private static partial void LogHandleFailed(ILogger logger, Exception exception);
}
