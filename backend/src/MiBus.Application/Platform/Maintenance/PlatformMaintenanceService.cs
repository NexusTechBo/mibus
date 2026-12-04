using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform.Maintenance;

public sealed record PartitionChange(string Action, string PartitionName);

public interface IPositionPartitionMaintenance
{
    Task<IReadOnlyList<PartitionChange>> MaintainAsync(int monthsAhead, int retentionDays, CancellationToken cancellationToken);
}

public sealed class PlatformMaintenanceService(
    IPlatformDbContext db,
    IPositionPartitionMaintenance partitions,
    TimeProvider timeProvider)
{
    public static readonly TimeSpan ExpiredRefreshTokenGrace = TimeSpan.FromDays(1);

    public async Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken) =>
        await db.Tenants.AsNoTracking()
            .Where(t => t.Status == TenantStatus.Active)
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<int> PurgeExpiredRefreshTokensAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        var cutoff = timeProvider.GetUtcNow() - ExpiredRefreshTokenGrace;
        var total = 0;
        while (true)
        {
            var deleted = await db.RefreshTokens
                .Where(r => r.ExpiresAt < cutoff)
                .OrderBy(r => r.Id)
                .Take(batchSize)
                .ExecuteDeleteAsync(cancellationToken);
            total += deleted;
            if (deleted < batchSize)
            {
                return total;
            }
        }
    }

    public Task<IReadOnlyList<PartitionChange>> MaintainPositionPartitionsAsync(
        int monthsAhead,
        int retentionDays,
        CancellationToken cancellationToken) =>
        partitions.MaintainAsync(monthsAhead, retentionDays, cancellationToken);
}
