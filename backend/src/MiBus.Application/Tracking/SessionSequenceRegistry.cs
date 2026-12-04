using System.Collections.Concurrent;

namespace MiBus.Application.Tracking;

internal sealed class SessionSequenceRegistry(int maxSessions)
{
    private readonly ConcurrentDictionary<(Guid DriverId, Guid SessionId), SequenceWindow> _sessions = new();
    private readonly Lock _evictionLock = new();

    public int Count => _sessions.Count;

    public SequenceWindow GetOrAdd(Guid driverId, Guid sessionId)
    {
        var key = (driverId, sessionId);
        if (_sessions.TryGetValue(key, out var window))
        {
            return window;
        }

        if (_sessions.Count >= maxSessions)
        {
            EvictLeastRecentlyUsed();
        }

        return _sessions.GetOrAdd(key, static _ => new SequenceWindow());
    }

    private void EvictLeastRecentlyUsed()
    {
        lock (_evictionLock)
        {
            if (_sessions.Count < maxSessions)
            {
                return;
            }

            var toEvict = Math.Max(1, maxSessions / 10);
            var victims = _sessions
                .OrderBy(entry => entry.Value.LastActivityTicks)
                .Take(toEvict)
                .Select(entry => entry.Key)
                .ToList();

            foreach (var key in victims)
            {
                _sessions.TryRemove(key, out _);
            }
        }
    }
}
