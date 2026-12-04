using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public interface IPositionIngestionService
{
    Task<PositionIngestionOutcome> IngestAsync(
        DriverIdentity driver,
        PositionBatch batch,
        PositionTransport transport,
        CancellationToken cancellationToken);
}
