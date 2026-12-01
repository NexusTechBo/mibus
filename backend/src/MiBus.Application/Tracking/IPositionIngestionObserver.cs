namespace MiBus.Application.Tracking;

/// <summary>
/// Recibe el detalle de cada lote procesado. En Development lo implementan las estadísticas de la PoC;
/// en otros entornos se usa <see cref="NullPositionIngestionObserver"/>.
/// </summary>
public interface IPositionIngestionObserver
{
    /// <summary>Se llama una vez por lote válido, después de difundir. Debe ser rápido y no lanzar.</summary>
    /// <param name="batch">Detalle del lote procesado.</param>
    void OnBatchProcessed(ProcessedBatch batch);
}

/// <summary>Observador que no hace nada.</summary>
public sealed class NullPositionIngestionObserver : IPositionIngestionObserver
{
    /// <summary>Instancia compartida.</summary>
    public static readonly NullPositionIngestionObserver Instance = new();

    /// <inheritdoc />
    public void OnBatchProcessed(ProcessedBatch batch)
    {
    }
}
