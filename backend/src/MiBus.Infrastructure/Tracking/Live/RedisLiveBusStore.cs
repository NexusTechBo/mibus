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

    public async Task<LiveRead<IReadOnlyList<LiveBusState>>> GetLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken)
    {
        var read = await GetLinesAsync([new LiveLineKey(lineId, direction)], cancellationToken);
        return read.IsAvailable ? LiveRead<IReadOnlyList<LiveBusState>>.Of(read.Value[0]) : LiveRead<IReadOnlyList<LiveBusState>>.Unavailable;
    }

    public Task<LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>> GetLinesAsync(
        IReadOnlyList<LiveLineKey> lines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return ReadSetsAsync(
            [.. lines.Select(line => Enum.IsDefined(line.Direction)
                ? new SetQuery(
                    LineKey(line.LineId, line.Direction),
                    state => state.LineId == line.LineId && state.Direction == line.Direction,
                    ["line", LiveBusHash.Format(line.LineId), line.Direction.ToString()])
                : null)],
            cancellationToken);
    }

    public async Task<LiveRead<IReadOnlyList<LiveBusState>>> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var read = await ReadSetsAsync(
            [new SetQuery(TenantKey(tenantId), state => state.TenantId == tenantId, ["tenant", LiveBusHash.Format(tenantId), string.Empty])],
            cancellationToken);
        return read.IsAvailable ? LiveRead<IReadOnlyList<LiveBusState>>.Of(read.Value[0]) : LiveRead<IReadOnlyList<LiveBusState>>.Unavailable;
    }

    private async Task<LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>> ReadSetsAsync(
        IReadOnlyList<SetQuery?> queries,
        CancellationToken cancellationToken)
    {
        if (queries.All(query => query is null))
        {
            return LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Of([.. queries.Select(_ => (IReadOnlyList<LiveBusState>)[])]);
        }

        var database = await DatabaseAsync();
        if (database is null)
        {
            return LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Unavailable;
        }

        try
        {
            var cutoff = StaleCutoffMs();
            var memberReads = queries
                .Select(query => query is null
                    ? Task.FromResult(Array.Empty<RedisValue>())
                    : database.SortedSetRangeByScoreAsync(query.Key, cutoff, double.PositiveInfinity, Exclude.Start))
                .ToArray();
            var members = await Task.WhenAll(memberReads).WaitAsync(cancellationToken);

            var hashReads = members
                .Select(set => set
                    .Select(member => Guid.TryParse(member.ToString(), out var busId) ? busId : Guid.Empty)
                    .Select(busId => (BusId: busId, Read: busId == Guid.Empty ? Task.FromResult(Array.Empty<HashEntry>()) : database.HashGetAllAsync(BusKey(busId))))
                    .ToArray())
                .ToArray();
            await Task.WhenAll(hashReads.SelectMany(set => set.Select(entry => entry.Read))).WaitAsync(cancellationToken);

            var results = new IReadOnlyList<LiveBusState>[queries.Count];
            for (var q = 0; q < queries.Count; q++)
            {
                var query = queries[q];
                if (query is null)
                {
                    results[q] = [];
                    continue;
                }

                var states = new List<LiveBusState>(members[q].Length);
                var orphans = new List<RedisValue>();
                for (var i = 0; i < members[q].Length; i++)
                {
                    var (busId, read) = hashReads[q][i];
                    var state = busId == Guid.Empty ? null : LiveBusHash.Parse(busId, read.Result);
                    if (state is not null && query.Belongs(state))
                    {
                        states.Add(state);
                    }
                    else
                    {
                        orphans.Add(members[q][i]);
                    }
                }

                if (orphans.Count > 0)
                {
                    RedisKey[] keys = [query.Key, .. orphans.Select(member => BusKey(member.ToString()))];
                    RedisValue[] values = [.. query.Expected, .. orphans];
                    _ = database.ScriptEvaluateAsync(LiveBusScripts.RemoveInconsistentMembers, keys, values, CommandFlags.FireAndForget);
                }

                results[q] = [.. states.OrderBy(state => state.BusId)];
            }

            return LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Of(results);
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            LogFailure(logger, exception, nameof(ReadSetsAsync));
            return LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Unavailable;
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

    private sealed record SetQuery(RedisKey Key, Func<LiveBusState, bool> Belongs, RedisValue[] Expected);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Redis no respondió en {Operation}.")]
    private static partial void LogFailure(ILogger logger, Exception exception, string operation);
}
