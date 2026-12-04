using System.Globalization;
using MiBus.Application.Tracking.Live;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MiBus.Infrastructure.Tracking.Live;

public sealed partial class RedisLiveSignals(RedisConnection connection, ILogger<RedisLiveSignals> logger) : ILiveSignals
{
    public static readonly TimeSpan SeenTtl = TimeSpan.FromHours(6);

    private readonly string _prefix = connection.KeyPrefix;

    public void MarkSeen(Guid shiftId, DateTimeOffset receivedAt)
    {
        _ = MarkSeenAsync(shiftId, receivedAt);
    }

    public async Task<LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>> LastSeenAsync(
        IReadOnlyCollection<Guid> shiftIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shiftIds);
        try
        {
            var database = await connection.GetDatabaseAsync().WaitAsync(cancellationToken);
            if (database is null)
            {
                return LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>.Unavailable;
            }

            var ids = shiftIds.ToArray();
            var values = ids.Length == 0 ? [] : await database.StringGetAsync([.. ids.Select(SeenKey)]);
            var seen = new Dictionary<Guid, DateTimeOffset>();
            for (var i = 0; i < ids.Length; i++)
            {
                if (values[i].HasValue && long.TryParse(values[i].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms))
                {
                    seen[ids[i]] = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                }
            }

            return LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>.Of(seen);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(LastSeenAsync));
            return LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>.Unavailable;
        }
    }

    public async Task ReportHistoryBehindAsync(TimeSpan ttl, CancellationToken cancellationToken)
    {
        try
        {
            var database = await connection.GetDatabaseAsync().WaitAsync(cancellationToken);
            if (database is not null)
            {
                await database.StringSetAsync(HistoryBehindKey, "1", ttl);
            }
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(ReportHistoryBehindAsync));
        }
    }

    public async Task<LiveRead<bool>> IsHistoryBehindAsync(CancellationToken cancellationToken)
    {
        try
        {
            var database = await connection.GetDatabaseAsync().WaitAsync(cancellationToken);
            return database is null
                ? LiveRead<bool>.Unavailable
                : LiveRead<bool>.Of(await database.KeyExistsAsync(HistoryBehindKey));
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(IsHistoryBehindAsync));
            return LiveRead<bool>.Unavailable;
        }
    }

    private RedisKey HistoryBehindKey => $"{_prefix}history:behind";

    private RedisKey SeenKey(Guid shiftId) => $"{_prefix}seen:{shiftId:D}";

    private async Task MarkSeenAsync(Guid shiftId, DateTimeOffset receivedAt)
    {
        try
        {
            var database = await connection.GetDatabaseAsync();
            if (database is null)
            {
                return;
            }

            await database.StringSetAsync(
                SeenKey(shiftId),
                receivedAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
                SeenTtl,
                flags: CommandFlags.FireAndForget);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(MarkSeen));
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Operación {Operation} de señales en Redis omitida.")]
    private static partial void LogFailure(ILogger logger, Exception exception, string operation);
}
