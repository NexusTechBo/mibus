using MiBus.Domain;

namespace MiBus.Application.Tracking.Live;

public sealed class LiveLineCache(ILiveBusStore store, LiveBusOptions options, TimeProvider timeProvider)
{
    private static readonly TimeSpan PurgeEvery = TimeSpan.FromMinutes(1);

    private static readonly LiveLineKey AvailabilityProbe = new(Guid.Empty, Direction.Outbound);

    private readonly Lock _lock = new();
    private readonly Dictionary<LiveLineKey, Entry> _entries = [];
    private DateTimeOffset _nextPurge = timeProvider.GetUtcNow() + PurgeEvery;

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await GetLinesAsync([AvailabilityProbe], cancellationToken)).IsAvailable;

    public async Task<LiveRead<IReadOnlyList<LiveBusState>>> GetLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken)
    {
        if (options.LineReadCacheTtl <= TimeSpan.Zero)
        {
            return await store.GetLineAsync(lineId, direction, cancellationToken);
        }

        var read = await GetLinesAsync([new LiveLineKey(lineId, direction)], cancellationToken);
        return read.IsAvailable
            ? LiveRead<IReadOnlyList<LiveBusState>>.Of(read.Value[0])
            : LiveRead<IReadOnlyList<LiveBusState>>.Unavailable;
    }

    public async Task<LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>> GetLinesAsync(
        IReadOnlyList<LiveLineKey> lines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (options.LineReadCacheTtl <= TimeSpan.Zero || lines.Count == 0)
        {
            return await store.GetLinesAsync(lines, cancellationToken);
        }

        var reads = new Task<LiveRead<IReadOnlyList<LiveBusState>>>[lines.Count];
        var missing = new List<(LiveLineKey Key, Entry Entry)>();
        lock (_lock)
        {
            var now = timeProvider.GetUtcNow();
            PurgeExpired(now);
            for (var index = 0; index < lines.Count; index++)
            {
                var key = lines[index];
                if (!_entries.TryGetValue(key, out var entry) || !IsFresh(entry, now))
                {
                    entry = new Entry();
                    _entries[key] = entry;
                    missing.Add((key, entry));
                }

                reads[index] = entry.Read.Task;
            }
        }

        if (missing.Count > 0)
        {
            _ = FetchAsync(missing);
        }

        var results = await Task.WhenAll(reads).WaitAsync(cancellationToken);
        return results.All(read => read.IsAvailable)
            ? LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Of([.. results.Select(read => read.Value)])
            : LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Unavailable;
    }

    private async Task FetchAsync(List<(LiveLineKey Key, Entry Entry)> missing)
    {
        LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>> read;
        try
        {
            read = await store.GetLinesAsync([.. missing.Select(item => item.Key)], CancellationToken.None);
        }
        catch (Exception exception)
        {
            Complete(missing, entry => entry.Read.TrySetException(exception), keep: false);
            return;
        }

        if (!read.IsAvailable)
        {
            Complete(missing, entry => entry.Read.TrySetResult(LiveRead<IReadOnlyList<LiveBusState>>.Unavailable), keep: false);
            return;
        }

        var index = 0;
        var values = read.Value;
        Complete(missing, entry => entry.Read.TrySetResult(LiveRead<IReadOnlyList<LiveBusState>>.Of(values[index++])), keep: true);
    }

    private void Complete(List<(LiveLineKey Key, Entry Entry)> missing, Action<Entry> complete, bool keep)
    {
        lock (_lock)
        {
            var completedAt = timeProvider.GetUtcNow();
            foreach (var (key, entry) in missing)
            {
                entry.CompletedAt = completedAt;
                if (!keep && _entries.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
                {
                    _entries.Remove(key);
                }
            }
        }

        foreach (var (_, entry) in missing)
        {
            complete(entry);
        }
    }

    private bool IsFresh(Entry entry, DateTimeOffset now) =>
        entry.CompletedAt is not { } completedAt || now - completedAt < options.LineReadCacheTtl;

    private void PurgeExpired(DateTimeOffset now)
    {
        if (now < _nextPurge)
        {
            return;
        }

        _nextPurge = now + PurgeEvery;
        foreach (var (key, entry) in _entries.Where(pair => !IsFresh(pair.Value, now)).ToList())
        {
            _entries.Remove(key);
        }
    }

    private sealed class Entry
    {
        public TaskCompletionSource<LiveRead<IReadOnlyList<LiveBusState>>> Read { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public DateTimeOffset? CompletedAt { get; set; }
    }
}
