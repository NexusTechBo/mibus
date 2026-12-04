namespace MiBus.Infrastructure.Tracking.Live;

internal static class LiveBusScripts
{
    public const int Stale = 0;

    public const int Updated = 1;

    public const int UpdatedAfterDirectionChange = 2;

    public const string UpdatePosition = """
        local current = redis.call('HMGET', KEYS[1], 'shiftId', 'tripSeq', 'recordedAtMs', 'closedShiftId', 'lineId', 'direction')
        local shift = ARGV[1]
        local seq = tonumber(ARGV[2])
        local at = tonumber(ARGV[3])
        if current[4] == shift then
          return { 0 }
        end
        if current[1] then
          local currentAt = tonumber(current[3])
          if current[1] == shift then
            local currentSeq = tonumber(current[2])
            if currentSeq and (seq < currentSeq or (seq == currentSeq and currentAt and at <= currentAt)) then
              return { 0 }
            end
          else
            if currentAt and at <= currentAt then
              return { 0 }
            end
          end
        end
        local code = 1
        if current[5] == ARGV[7] and current[6] and current[6] ~= ARGV[8] then
          redis.call('ZREM', KEYS[4], ARGV[6])
          code = 2
        end
        if current[1] and current[1] ~= shift then
          redis.call('DEL', KEYS[1])
        end
        local sets = {}
        local deletes = {}
        for i = 9, #ARGV, 2 do
          if ARGV[i + 1] == '' then
            deletes[#deletes + 1] = ARGV[i]
          else
            sets[#sets + 1] = ARGV[i]
            sets[#sets + 1] = ARGV[i + 1]
          end
        end
        if #deletes > 0 then
          redis.call('HDEL', KEYS[1], unpack(deletes))
        end
        redis.call('HSET', KEYS[1], unpack(sets))
        redis.call('EXPIRE', KEYS[1], tonumber(ARGV[4]))
        redis.call('ZADD', KEYS[2], at, ARGV[6])
        redis.call('ZADD', KEYS[3], at, ARGV[6])
        redis.call('ZREMRANGEBYSCORE', KEYS[2], '-inf', '(' .. ARGV[5])
        redis.call('ZREMRANGEBYSCORE', KEYS[3], '-inf', '(' .. ARGV[5])
        local occupancy = redis.call('HMGET', KEYS[1], 'occupancy', 'occupancyAtMs')
        return { code, occupancy[1] or '', occupancy[2] or '', current[6] or '' }
        """;

    public const string StartTrip = """
        local current = redis.call('HMGET', KEYS[1], 'shiftId', 'tripSeq')
        if current[1] ~= ARGV[1] then
          return 0
        end
        local currentSeq = tonumber(current[2])
        if currentSeq and currentSeq >= tonumber(ARGV[3]) then
          return 0
        end
        redis.call('ZREM', KEYS[2], ARGV[6])
        redis.call('HSET', KEYS[1], 'tripId', ARGV[2], 'tripSeq', ARGV[3], 'direction', ARGV[4], 'routeId', ARGV[5])
        redis.call('HDEL', KEYS[1], 'routeLengthM', 'progressM', 'offRouteM', 'avgSpeedKmh', 'samples')
        return 1
        """;

    public const string RemoveBus = """
        local current = redis.call('HMGET', KEYS[1], 'shiftId', 'lineId', 'direction')
        if current[1] and current[1] ~= ARGV[1] then
          return false
        end
        redis.call('DEL', KEYS[1])
        redis.call('HSET', KEYS[1], 'closedShiftId', ARGV[1])
        redis.call('EXPIRE', KEYS[1], tonumber(ARGV[3]))
        redis.call('ZREM', KEYS[2], ARGV[2])
        redis.call('ZREM', KEYS[3], ARGV[2])
        redis.call('ZREM', KEYS[4], ARGV[2])
        if not current[1] then
          return false
        end
        return { current[2] or '', current[3] or '' }
        """;

    public const string SetOccupancy = """
        local current = redis.call('HMGET', KEYS[1], 'shiftId', 'closedShiftId', 'recordedAtMs')
        if current[2] == ARGV[1] then
          return false
        end
        if current[1] and current[1] ~= ARGV[1] then
          if current[3] then
            return false
          end
          redis.call('DEL', KEYS[1])
        end
        redis.call('HSET', KEYS[1], 'shiftId', ARGV[1], 'occupancy', ARGV[2], 'occupancyAtMs', ARGV[3])
        redis.call('EXPIRE', KEYS[1], tonumber(ARGV[4]))
        return redis.call('HGETALL', KEYS[1])
        """;

    public const string RemoveInconsistentMembers = """
        local removed = 0
        for i = 2, #KEYS do
          local member = ARGV[i + 2]
          local hash = redis.call('HMGET', KEYS[i], 'recordedAtMs', 'lineId', 'direction', 'tenantId')
          local consistent = hash[1] ~= false
          if consistent and ARGV[1] == 'line' then
            consistent = hash[2] == ARGV[2] and hash[3] == ARGV[3]
          elseif consistent and ARGV[1] == 'tenant' then
            consistent = hash[4] == ARGV[2]
          end
          if not consistent then
            removed = removed + redis.call('ZREM', KEYS[1], member)
          end
        end
        return removed
        """;
}
