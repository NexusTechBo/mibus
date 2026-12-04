using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.Application.Public;

public interface IPublicLineDirectory
{
    ValueTask<bool> IsPublicAsync(Guid lineId, CancellationToken cancellationToken);
}

public sealed class PublicLineDirectory : IPublicLineDirectory
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);

    private readonly Func<CancellationToken, Task<IReadOnlyCollection<Guid>>> _load;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private Snapshot? _snapshot;
    private Task<Snapshot>? _loading;

    public PublicLineDirectory(IServiceScopeFactory scopeFactory, TimeProvider timeProvider)
        : this(cancellationToken => LoadPublicLinesAsync(scopeFactory, cancellationToken), timeProvider)
    {
    }

    internal PublicLineDirectory(Func<CancellationToken, Task<IReadOnlyCollection<Guid>>> load, TimeProvider timeProvider)
    {
        _load = load;
        _timeProvider = timeProvider;
    }

    public async ValueTask<bool> IsPublicAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        if (snapshot is null || snapshot.ExpiresAt <= _timeProvider.GetUtcNow())
        {
            snapshot = await RefreshAsync().WaitAsync(cancellationToken);
        }

        return snapshot.LineIds.Contains(lineId);
    }

    private Task<Snapshot> RefreshAsync()
    {
        lock (_lock)
        {
            if (_snapshot is { } current && current.ExpiresAt > _timeProvider.GetUtcNow())
            {
                return Task.FromResult(current);
            }

            if (_loading is null || _loading.IsCompleted)
            {
                _loading = LoadAsync();
            }

            return _loading;
        }
    }

    private async Task<Snapshot> LoadAsync()
    {
        var lineIds = await _load(CancellationToken.None);
        var snapshot = new Snapshot(lineIds.ToHashSet(), _timeProvider.GetUtcNow() + RefreshInterval);
        Volatile.Write(ref _snapshot, snapshot);
        return snapshot;
    }

    private static async Task<IReadOnlyCollection<Guid>> LoadPublicLinesAsync(IServiceScopeFactory scopeFactory, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IPublicDbContext>();
        return await (
                from line in db.Lines
                join tenant in db.Tenants on line.TenantId equals tenant.Id
                where line.Active
                select line.Id)
            .ToListAsync(cancellationToken);
    }

    private sealed record Snapshot(HashSet<Guid> LineIds, DateTimeOffset ExpiresAt);
}
