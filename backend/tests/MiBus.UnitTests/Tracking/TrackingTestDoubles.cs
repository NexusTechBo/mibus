using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;

namespace MiBus.UnitTests.Tracking;

/// <summary>Reloj manual para pruebas.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Notificador que guarda los eventos difundidos.</summary>
internal sealed class RecordingNotifier : IBusPositionNotifier
{
    public List<BusMoved> Sent { get; } = [];

    public Task NotifyBusMovedAsync(BusMoved busMoved, CancellationToken cancellationToken)
    {
        lock (Sent)
        {
            Sent.Add(busMoved);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Observador que guarda los lotes procesados.</summary>
internal sealed class RecordingObserver : IPositionIngestionObserver
{
    public List<ProcessedBatch> Batches { get; } = [];

    public void OnBatchProcessed(ProcessedBatch batch) => Batches.Add(batch);
}

/// <summary>Datos de prueba de tracking.</summary>
internal static class TrackingData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 5, 10, TimeSpan.Zero);

    public static readonly PositionSender Bus1 = new(
        Guid.Parse("00000000-0000-0000-0000-000000000001"),
        Guid.Parse("00000000-0000-0000-0000-00000000b001"),
        Guid.Parse("00000000-0000-0000-0000-000000000105"),
        Direction.Outbound);

    public static PositionDto Position(
        long seq,
        DateTimeOffset? recordedAt = null,
        double lat = -17.3935,
        double lng = -66.1570,
        double accuracyM = 8.5,
        double? speedKmh = 23.4,
        double? heading = 270) =>
        new(seq, lat, lng, accuracyM, recordedAt ?? Now.AddSeconds(-10), speedKmh, heading);

    public static PositionBatch Batch(Guid sessionId, params PositionDto[] positions) => new(sessionId, positions);
}
