using System.Collections.Concurrent;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public sealed class LineBroadcastOptions
{
    public const string Section = "Tracking";

    public static readonly TimeSpan MaxInterval = TimeSpan.FromMinutes(5);

    public TimeSpan LineBroadcastMinInterval { get; set; } = TimeSpan.FromSeconds(10);

    public bool IsValid => LineBroadcastMinInterval >= TimeSpan.Zero && LineBroadcastMinInterval <= MaxInterval;
}

public sealed class LineBroadcastThrottle
{
    public const int MaxEntries = 20_000;

    public static readonly TimeSpan EntryLifetime = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan MaxTolerance = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan PurgeEvery = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _threshold;
    private readonly Lock _purgeLock = new();
    private long _nextPurgeAtTicks;

    public LineBroadcastThrottle(LineBroadcastOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        _timeProvider = timeProvider;
        _interval = options.LineBroadcastMinInterval;
        var tolerance = TimeSpan.FromTicks(Math.Min(MaxTolerance.Ticks, _interval.Ticks / 10));
        _threshold = _interval - tolerance;
        _nextPurgeAtTicks = (timeProvider.GetUtcNow() + PurgeEvery).UtcTicks;
    }

    public bool IsEnabled => _interval > TimeSpan.Zero;

    public int Count => _entries.Count;

    public bool ShouldSendToLine(BusMoved busMoved)
    {
        ArgumentNullException.ThrowIfNull(busMoved);
        if (!IsEnabled)
        {
            return true;
        }

        var now = _timeProvider.GetUtcNow();
        PurgeIfDue(now);
        while (true)
        {
            if (!_entries.TryGetValue(busMoved.BusId, out var entry))
            {
                if (_entries.Count >= MaxEntries)
                {
                    return true;
                }

                entry = _entries.GetOrAdd(busMoved.BusId, _ => new Entry());
            }

            if (TryDecide(entry, busMoved, now) is { } send)
            {
                return send;
            }
        }
    }

    private bool? TryDecide(Entry entry, BusMoved busMoved, DateTimeOffset now)
    {
        lock (entry)
        {
            if (entry.Removed)
            {
                return null;
            }

            var send = !entry.HasSent
                || entry.LineId != busMoved.LineId
                || entry.Direction != busMoved.Direction
                || entry.Occupancy != busMoved.Occupancy
                || busMoved.RecordedAt - entry.LastSentRecordedAt >= _threshold;
            entry.TouchedAt = now;
            if (send)
            {
                entry.HasSent = true;
                entry.LineId = busMoved.LineId;
                entry.Direction = busMoved.Direction;
                entry.Occupancy = busMoved.Occupancy;
                entry.LastSentRecordedAt = busMoved.RecordedAt;
            }

            return send;
        }
    }

    public void Forget(BusRemoved busRemoved)
    {
        ArgumentNullException.ThrowIfNull(busRemoved);
        if (!_entries.TryGetValue(busRemoved.BusId, out var entry))
        {
            return;
        }

        lock (entry)
        {
            if (entry.LineId == busRemoved.LineId && entry.Direction == busRemoved.Direction)
            {
                entry.HasSent = false;
            }
        }
    }

    private void PurgeIfDue(DateTimeOffset now)
    {
        if (now.UtcTicks < Volatile.Read(ref _nextPurgeAtTicks))
        {
            return;
        }

        lock (_purgeLock)
        {
            if (now.UtcTicks < Volatile.Read(ref _nextPurgeAtTicks))
            {
                return;
            }

            Volatile.Write(ref _nextPurgeAtTicks, (now + PurgeEvery).UtcTicks);
            var cutoff = now - EntryLifetime;
            foreach (var (busId, entry) in _entries)
            {
                lock (entry)
                {
                    if (entry.TouchedAt < cutoff)
                    {
                        entry.Removed = true;
                        _entries.TryRemove(new KeyValuePair<Guid, Entry>(busId, entry));
                    }
                }
            }
        }
    }

    private sealed class Entry
    {
        public bool HasSent { get; set; }

        public Guid LineId { get; set; }

        public Direction Direction { get; set; }

        public OccupancyLevel? Occupancy { get; set; }

        public DateTimeOffset LastSentRecordedAt { get; set; }

        public DateTimeOffset TouchedAt { get; set; }

        public bool Removed { get; set; }
    }
}
