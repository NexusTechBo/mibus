using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain;

namespace MiBus.UnitTests.Tracking;

internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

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

internal sealed class RecordingObserver : IPositionIngestionObserver
{
    public List<ProcessedBatch> Batches { get; } = [];

    public void OnBatchProcessed(ProcessedBatch batch) => Batches.Add(batch);
}

internal sealed class FakeShiftResolver : IActiveShiftResolver
{
    private readonly Dictionary<Guid, ShiftAssignment?> _shifts = [];

    public int Calls { get; private set; }

    public void Set(ShiftAssignment? shift, Guid? driverId = null) => _shifts[driverId ?? shift!.DriverId] = shift;

    public ValueTask<ShiftAssignment?> ResolveAsync(Guid tenantId, Guid driverId, CancellationToken cancellationToken)
    {
        Calls++;
        return ValueTask.FromResult(
            _shifts.TryGetValue(driverId, out var shift) && shift?.TenantId == tenantId ? shift : null);
    }
}

internal static class TrackingData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 5, 10, TimeSpan.Zero);

    public static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid BusId = Guid.Parse("00000000-0000-0000-0000-00000000b001");
    public static readonly Guid LineId = Guid.Parse("00000000-0000-0000-0000-000000000105");

    public static readonly DriverIdentity Driver1 = new(TenantId, Guid.Parse("00000000-0000-0000-0000-0000000d0001"));

    public static readonly ShiftAssignment Shift1 = new(
        Guid.Parse("00000000-0000-0000-0000-000000050001"),
        TenantId,
        Driver1.DriverId,
        BusId,
        LineId,
        Now.AddHours(-2),
        null,
        [new ShiftTripWindow(Guid.Parse("00000000-0000-0000-0000-0000000a0001"), 1, Direction.Outbound, Now.AddHours(-2))]);

    public static readonly PositionSender Bus1 = new(TenantId, Driver1.DriverId, Shift1.ShiftId, BusId, LineId);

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
