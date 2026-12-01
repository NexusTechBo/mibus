using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public interface IPositionIngestionService
{
    Task<PositionIngestionOutcome> IngestAsync(
        PositionSender sender,
        PositionBatch batch,
        PositionTransport transport,
        CancellationToken cancellationToken);
}
