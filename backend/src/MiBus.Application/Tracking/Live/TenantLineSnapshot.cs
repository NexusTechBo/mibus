using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain;

namespace MiBus.Application.Tracking.Live;

public sealed class TenantLineSnapshot(ITenantLineReader lines, ILiveBusStore store)
{
    public Task<bool> BelongsToTenantAsync(Guid tenantId, Guid lineId, CancellationToken cancellationToken) =>
        lines.BelongsToTenantAsync(tenantId, lineId, cancellationToken);

    public async Task<LiveRead<IReadOnlyList<LiveBusState>>> ReadAsync(Guid tenantId, Guid lineId, CancellationToken cancellationToken)
    {
        var read = await store.GetLinesAsync(
            [new LiveLineKey(lineId, Direction.Outbound), new LiveLineKey(lineId, Direction.Inbound)],
            cancellationToken);
        if (!read.IsAvailable)
        {
            return LiveRead<IReadOnlyList<LiveBusState>>.Unavailable;
        }

        return LiveRead<IReadOnlyList<LiveBusState>>.Of(
            [.. read.Value.SelectMany(states => states).Where(state => state.TenantId == tenantId && state.LineId == lineId)]);
    }
}
