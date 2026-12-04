using System.Collections.Concurrent;

namespace MiBus.Application.Tracking.Ingestion;

public interface IActiveShiftCache
{
    void Invalidate(Guid driverId);
}

public sealed class ActiveShiftCache : IActiveShiftCache
{
    public static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(15);

    public const int MaxEntries = 20_000;

    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();
    private long _generation;

    public long Generation => Interlocked.Read(ref _generation);

    public int Count => _entries.Count;

    public bool TryGet(Guid driverId, DateTimeOffset now, out ShiftAssignment? assignment)
    {
        if (_entries.TryGetValue(driverId, out var entry) && entry.ExpiresAt > now)
        {
            assignment = entry.Assignment;
            return true;
        }

        assignment = null;
        return false;
    }

    public void Set(Guid driverId, long generation, ShiftAssignment? assignment, DateTimeOffset now)
    {
        if (_entries.Count >= MaxEntries)
        {
            _entries.Clear();
        }

        _entries[driverId] = new Entry(assignment, now + TimeToLive);
        if (Generation != generation)
        {
            _entries.TryRemove(driverId, out _);
        }
    }

    public void Invalidate(Guid driverId)
    {
        Interlocked.Increment(ref _generation);
        _entries.TryRemove(driverId, out _);
    }

    private sealed record Entry(ShiftAssignment? Assignment, DateTimeOffset ExpiresAt);
}
