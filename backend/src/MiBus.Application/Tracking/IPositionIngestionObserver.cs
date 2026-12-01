namespace MiBus.Application.Tracking;

public interface IPositionIngestionObserver
{
    void OnBatchProcessed(ProcessedBatch batch);
}

public sealed class NullPositionIngestionObserver : IPositionIngestionObserver
{
    public static readonly NullPositionIngestionObserver Instance = new();

    public void OnBatchProcessed(ProcessedBatch batch)
    {
    }
}
