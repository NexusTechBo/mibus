using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MiBus.Infrastructure.Tracking.Live;

public sealed partial class RedisLiveBusStore(
    RedisConnection connection,
    LiveBusOptions options,
    TimeProvider timeProvider,
    ILogger<RedisLiveBusStore> logger) : ILiveBusStore
{
    private readonly string _prefix = connection.KeyPrefix;

    public async Task<LiveRead<LiveBusState?>> GetAsync(Guid busId, CancellationToken cancellationToken)
    {
        var database = await DatabaseAsync();
        if (database is null)
        {
            return LiveRead<LiveBusState?>.Unavailable;
        }

        try
        {
            var entries = await database.HashGetAllAsync(BusKey(busId)).WaitAsync(cancellationToken);
            return LiveRead<LiveBusState?>.Of(LiveBusHash.Parse(busId, entries));
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(GetAsync));
            return LiveRead<LiveBusState?>.Unavailable;
        }
    }

    public async Task<LiveWrite> TryUpdatePositionAsync(LiveBusState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!Enum.IsDefined(state.Direction))
        {
            throw new ArgumentOutOfRangeException(nameof(state), state.Direction, "El sentido no es válido.");
        }

        var database = await DatabaseAsync();
        if (database is null)
        {
            return LiveWrite.Unavailable;
        }

        var fields = LiveBusHash.PositionFields(state);
        var values = new RedisValue[8 + (fields.Count * 2)];
        values[0] = LiveBusHash.Format(state.ShiftId);
        values[1] = state.TripSequence;
        values[2] = state.RecordedAt.ToUnixTimeMilliseconds();
        values[3] = TtlSeconds;
        values[4] = StaleCutoffMs();
        values[5] = LiveBusHash.Format(state.BusId);
        values[6] = LiveBusHash.Format(state.LineId);
        values[7] = state.Direction.ToString();
        for (var i = 0; i < fields.Count; i++)
        {
            values[8 + (i * 2)] = fields[i].Key;
            values[9 + (i * 2)] = fields[i].Value;
        }

        try
        {
            var result = await database.ScriptEvaluateAsync(
                    LiveBusScripts.UpdatePosition,
                    [
                        BusKey(state.BusId),
                        LineKey(state.LineId, state.Direction),
                        TenantKey(state.TenantId),
                        LineKey(state.LineId, Opposite(state.Direction)),
                    ],
                    values)
                .WaitAsync(cancellationToken);
            var parts = (RedisResult[])result!;
            var code = (int)parts[0];
            if (code == LiveBusScripts.Stale)
            {
                return LiveWrite.Stale;
            }

            return new LiveWrite(
                LiveWriteResult.Updated,
                code == LiveBusScripts.UpdatedAfterDirectionChange ? Opposite(state.Direction) : null,
                Enum.TryParse<OccupancyLevel>(parts[1].ToString(), out var occupancy) && Enum.IsDefined(occupancy) ? occupancy : null,
                long.TryParse(parts[2].ToString(), out var occupancyAtMs) ? DateTimeOffset.FromUnixTimeMilliseconds(occupancyAtMs) : null);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(TryUpdatePositionAsync));
            return LiveWrite.Unavailable;
        }
    }

    public async Task<bool> StartTripAsync(LiveTripStart trip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trip);
        if (!Enum.IsDefined(trip.OldDirection) || !Enum.IsDefined(trip.Direction))
        {
            return false;
        }

        var database = await DatabaseAsync();
        if (database is null)
        {
            return false;
        }

        try
        {
            var result = await database.ScriptEvaluateAsync(
                    LiveBusScripts.StartTrip,
                    [BusKey(trip.BusId), LineKey(trip.LineId, trip.OldDirection)],
                    [
                        LiveBusHash.Format(trip.ShiftId),
                        LiveBusHash.Format(trip.TripId),
                        trip.TripSequence,
                        trip.Direction.ToString(),
                        LiveBusHash.Format(trip.RouteId),
                        LiveBusHash.Format(trip.BusId),
                    ])
                .WaitAsync(cancellationToken);
            return (int)result == 1;
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(StartTripAsync));
            return false;
        }
    }

    public async Task<LiveBusRemoval?> RemoveAsync(Guid tenantId, Guid busId, Guid shiftId, Guid lineId, CancellationToken cancellationToken)
    {
        var database = await DatabaseAsync();
        if (database is null)
        {
            return null;
        }

        try
        {
            var result = await database.ScriptEvaluateAsync(
                    LiveBusScripts.RemoveBus,
                    [
                        BusKey(busId),
                        LineKey(lineId, Direction.Outbound),
                        LineKey(lineId, Direction.Inbound),
                        TenantKey(tenantId),
                    ],
                    [LiveBusHash.Format(shiftId), LiveBusHash.Format(busId), TtlSeconds])
                .WaitAsync(cancellationToken);
            if (result.IsNull || result.Resp2Type != ResultType.Array)
            {
                return null;
            }

            var parts = (RedisResult[])result!;
            return parts.Length == 2
                && Guid.TryParse(parts[0].ToString(), out var removedLine)
                && Enum.TryParse<Direction>(parts[1].ToString(), out var direction)
                && Enum.IsDefined(direction)
                    ? new LiveBusRemoval(busId, removedLine, direction)
                    : null;
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(RemoveAsync));
            return null;
        }
    }

    public async Task<LiveBusState?> SetOccupancyAsync(LiveOccupancy occupancy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(occupancy);
        var database = await DatabaseAsync();
        if (database is null)
        {
            return null;
        }

        try
        {
            var result = await database.ScriptEvaluateAsync(
                    LiveBusScripts.SetOccupancy,
                    [BusKey(occupancy.BusId)],
                    [
                        LiveBusHash.Format(occupancy.ShiftId),
                        occupancy.Level.ToString(),
                        occupancy.ReportedAt.ToUnixTimeMilliseconds(),
                        TtlSeconds,
                    ])
                .WaitAsync(cancellationToken);
            if (result.IsNull || result.Resp2Type != ResultType.Array)
            {
                return null;
            }

            var parts = (RedisResult[])result!;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i + 1 < parts.Length; i += 2)
            {
                fields[parts[i].ToString()] = parts[i + 1].ToString();
            }

            return LiveBusHash.Parse(occupancy.BusId, fields);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(SetOccupancyAsync));
            return null;
        }
    }

    public Task<LiveRead<IReadOnlyList<LiveBusState>>> GetLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken) =>
        Enum.IsDefined(direction)
            ? ReadSetAsync(
                LineKey(lineId, direction),
                state => state.LineId == lineId && state.Direction == direction,
                ["line", LiveBusHash.Format(lineId), direction.ToString()],
                cancellationToken)
            : Task.FromResult(LiveRead<IReadOnlyList<LiveBusState>>.Of([]));

    public Task<LiveRead<IReadOnlyList<LiveBusState>>> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken) =>
        ReadSetAsync(
            TenantKey(tenantId),
            state => state.TenantId == tenantId,
            ["tenant", LiveBusHash.Format(tenantId), string.Empty],
            cancellationToken);

    private async Task<LiveRead<IReadOnlyList<LiveBusState>>> ReadSetAsync(
        RedisKey setKey,
        Func<LiveBusState, bool> belongs,
        RedisValue[] expected,
        CancellationToken cancellationToken)
    {
        var database = await DatabaseAsync();
        if (database is null)
        {
            return LiveRead<IReadOnlyList<LiveBusState>>.Unavailable;
        }

        try
        {
            var members = await database.SortedSetRangeByScoreAsync(setKey, StaleCutoffMs(), double.PositiveInfinity, Exclude.Start)
                .WaitAsync(cancellationToken);
            var reads = new Task<HashEntry[]>[members.Length];
            var ids = new Guid[members.Length];
            for (var i = 0; i < members.Length; i++)
            {
                ids[i] = Guid.TryParse(members[i].ToString(), out var busId) ? busId : Guid.Empty;
                reads[i] = database.HashGetAllAsync(BusKey(ids[i]));
            }

            var hashes = await Task.WhenAll(reads).WaitAsync(cancellationToken);
            var states = new List<LiveBusState>(members.Length);
            var orphans = new List<int>();
            for (var i = 0; i < members.Length; i++)
            {
                var state = ids[i] == Guid.Empty ? null : LiveBusHash.Parse(ids[i], hashes[i]);
                if (state is not null && belongs(state))
                {
                    states.Add(state);
                }
                else
                {
                    orphans.Add(i);
                }
            }

            if (orphans.Count > 0)
            {
                RedisKey[] keys = [setKey, .. orphans.Select(index => BusKey(members[index].ToString()))];
                RedisValue[] values = [.. expected, .. orphans.Select(index => members[index])];
                _ = database.ScriptEvaluateAsync(LiveBusScripts.RemoveInconsistentMembers, keys, values, CommandFlags.FireAndForget);
            }

            return LiveRead<IReadOnlyList<LiveBusState>>.Of([.. states.OrderBy(state => state.BusId)]);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(ReadSetAsync));
            return LiveRead<IReadOnlyList<LiveBusState>>.Unavailable;
        }
    }

    private async Task<IDatabase?> DatabaseAsync()
    {
        try
        {
            return await connection.GetDatabaseAsync();
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, "Connect");
            return null;
        }
    }

    private long TtlSeconds => (long)Math.Ceiling(options.BusTtl.TotalSeconds);

    private long StaleCutoffMs() => (timeProvider.GetUtcNow() - options.BusTtl).ToUnixTimeMilliseconds();

    private RedisKey BusKey(Guid busId) => $"{_prefix}bus:{busId:D}";

    private RedisKey BusKey(string member) => $"{_prefix}bus:{member}";

    private RedisKey LineKey(Guid lineId, Direction direction) => direction switch
    {
        Direction.Outbound => $"{_prefix}line:{lineId:D}:outbound",
        Direction.Inbound => $"{_prefix}line:{lineId:D}:inbound",
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "El sentido no es válido."),
    };

    private static Direction Opposite(Direction direction) => direction == Direction.Outbound ? Direction.Inbound : Direction.Outbound;

    private RedisKey TenantKey(Guid tenantId) => $"{_prefix}tenant:{tenantId:D}:buses";

    [LoggerMessage(Level = LogLevel.Debug, Message = "Redis no respondió en {Operation}.")]
    private static partial void LogFailure(ILogger logger, Exception exception, string operation);
}
