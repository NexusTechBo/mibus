using System.Collections.Concurrent;

namespace MiBus.Application.Tracking;

/// <summary>
/// Ventanas de <c>seq</c> por sesión, con un tope de sesiones recordadas. La clave incluye el bus
/// autenticado además del <c>sessionId</c>, para que un emisor no pueda interferir con la sesión de otro.
/// </summary>
internal sealed class SessionSequenceRegistry(int maxSessions)
{
    private readonly ConcurrentDictionary<(Guid BusId, Guid SessionId), SequenceWindow> _sessions = new();
    private readonly Lock _evictionLock = new();

    /// <summary>Cantidad de sesiones recordadas.</summary>
    public int Count => _sessions.Count;

    /// <summary>Obtiene la ventana de la sesión, creándola (y olvidando las más inactivas si hace falta).</summary>
    public SequenceWindow GetOrAdd(Guid busId, Guid sessionId)
    {
        var key = (busId, sessionId);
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

    // Se olvida ~10 % de las sesiones de una vez para no recorrer el diccionario en cada sesión nueva.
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
