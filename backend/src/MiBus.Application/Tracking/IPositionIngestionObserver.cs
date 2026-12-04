namespace MiBus.Application.Tracking;

public interface IPositionIngestionObserver
{
    void OnBatchProcessed(ProcessedBatch batch);
}
