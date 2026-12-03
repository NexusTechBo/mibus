using MiBus.Application.Tracking;
using MiBus.Domain;

namespace MiBus.Infrastructure.Tracking.Poc;

public sealed class InMemoryPocStats(
    TimeProvider timeProvider,
    int maxSamplesPerDevice = InMemoryPocStats.DefaultMaxSamplesPerDevice,
    int maxLogEntries = InMemoryPocStats.DefaultMaxLogEntries) : IPocStats, IPositionIngestionObserver
{
    public const int DefaultMaxSamplesPerDevice = 100_000;

    public const int DefaultMaxLogEntries = 200_000;

    public static readonly TimeSpan GapThreshold = TimeSpan.FromSeconds(15);

    private readonly Lock _lock = new();
    private readonly Dictionary<(Guid BusId, PositionTransport Transport), DeviceAccumulator> _devices = [];
    private readonly Queue<PocPositionLogEntry> _log = new();

    public void OnBatchProcessed(ProcessedBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        lock (_lock)
        {
            var key = (batch.Sender.BusId, batch.Transport);
            if (!_devices.TryGetValue(key, out var device))
            {
                device = new DeviceAccumulator();
                _devices[key] = device;
            }

            device.Record(batch, maxSamplesPerDevice);

            foreach (var processed in batch.Positions)
            {
                var position = processed.Position;
                _log.Enqueue(new PocPositionLogEntry(
                    batch.ReceivedAt,
                    batch.Sender.BusId,
                    batch.Sender.ShiftId,
                    processed.Direction,
                    batch.Transport,
                    batch.SessionId,
                    position.Seq,
                    position.RecordedAt,
                    position.Lat,
                    position.Lng,
                    position.AccuracyM,
                    position.SpeedKmh,
                    position.Heading,
                    processed.Outcome,
                    processed.Broadcast,
                    processed.SanitizedFields));
                while (_log.Count > maxLogEntries)
                {
                    _log.Dequeue();
                }
            }
        }
    }

    public PocStatsSnapshot GetSnapshot()
    {
        lock (_lock)
        {
            var devices = _devices
                .OrderBy(entry => entry.Key.BusId)
                .ThenBy(entry => entry.Key.Transport)
                .Select(entry => entry.Value.ToStats(entry.Key.BusId, entry.Key.Transport))
                .ToList();

            return new PocStatsSnapshot(timeProvider.GetUtcNow(), GapThreshold.TotalSeconds, devices);
        }
    }

    public IReadOnlyList<PocPositionLogEntry> GetPositionLog()
    {
        lock (_lock)
        {
            return [.. _log];
        }
    }

    internal static double Percentile(IReadOnlyList<double> sorted, double percentile)
    {
        if (sorted.Count == 0)
        {
            return 0;
        }

        var rank = (int)Math.Ceiling(percentile / 100 * sorted.Count);
        return sorted[Math.Clamp(rank, 1, sorted.Count) - 1];
    }

    private sealed class DeviceAccumulator
    {
        private readonly Queue<double> _latenciesMs = new();
        private readonly Queue<DateTimeOffset> _acceptedRecordedAt = new();
        private long _batches;
        private long _accepted;
        private long _duplicates;
        private long _rejectedFuture;
        private long _rejectedCoordinates;
        private long _rejectedAccuracy;
        private long _rejectedOutsideShift;
        private long _broadcast;
        private Guid _lineId;
        private Guid _driverId;
        private Guid _shiftId;
        private Direction? _direction;
        private bool _shiftActive;
        private long _sanitizedFields;
        private DateTimeOffset? _lastReceivedAt;

        public void Record(ProcessedBatch batch, int maxSamples)
        {
            _batches++;
            _lastReceivedAt = batch.ReceivedAt;
            _lineId = batch.Sender.LineId;
            _driverId = batch.Sender.DriverId;
            _shiftId = batch.Sender.ShiftId;
            _shiftActive = batch.ShiftActive;
            _direction = batch.Positions
                .Where(p => p.Outcome == PositionOutcome.Accepted && p.Direction is not null)
                .MaxBy(p => p.Position.RecordedAt)?.Direction ?? _direction;

            foreach (var processed in batch.Positions)
            {
                switch (processed.Outcome)
                {
                    case PositionOutcome.Accepted:
                        _accepted++;
                        Enqueue(_latenciesMs, (batch.ReceivedAt - processed.Position.RecordedAt).TotalMilliseconds, maxSamples);
                        Enqueue(_acceptedRecordedAt, processed.Position.RecordedAt, maxSamples);
                        break;
                    case PositionOutcome.Duplicate:
                        _duplicates++;
                        break;
                    case PositionOutcome.RejectedFutureTimestamp:
                        _rejectedFuture++;
                        break;
                    case PositionOutcome.RejectedInvalidCoordinates:
                        _rejectedCoordinates++;
                        break;
                    case PositionOutcome.RejectedLowAccuracy:
                        _rejectedAccuracy++;
                        break;
                    case PositionOutcome.RejectedOutsideShift:
                        _rejectedOutsideShift++;
                        break;
                }

                if (processed.Broadcast)
                {
                    _broadcast++;
                }

                _sanitizedFields += processed.SanitizedFields;
            }
        }

        public PocDeviceStats ToStats(Guid busId, PositionTransport transport)
        {
            var latencies = _latenciesMs.Order().ToList();

            var recorded = _acceptedRecordedAt.Order().ToList();
            var gaps = 0;
            var maxGap = TimeSpan.Zero;
            for (var i = 1; i < recorded.Count; i++)
            {
                var gap = recorded[i] - recorded[i - 1];
                if (gap > GapThreshold)
                {
                    gaps++;
                }

                if (gap > maxGap)
                {
                    maxGap = gap;
                }
            }

            var rejected = _rejectedFuture + _rejectedCoordinates + _rejectedAccuracy + _rejectedOutsideShift;
            return new PocDeviceStats(
                busId,
                _lineId,
                _driverId,
                _shiftId,
                _direction,
                _shiftActive,
                transport,
                _batches,
                _accepted + _duplicates + rejected,
                _accepted,
                _duplicates,
                rejected,
                _rejectedFuture,
                _rejectedCoordinates,
                _rejectedAccuracy,
                _rejectedOutsideShift,
                _broadcast,
                _sanitizedFields,
                gaps,
                maxGap.TotalSeconds,
                new PocLatencyStats(
                    latencies.Count,
                    Percentile(latencies, 50),
                    Percentile(latencies, 95),
                    latencies.Count == 0 ? 0 : latencies[^1]),
                recorded.Count == 0 ? null : recorded[0],
                recorded.Count == 0 ? null : recorded[^1],
                _lastReceivedAt);
        }

        private static void Enqueue<T>(Queue<T> queue, T value, int max)
        {
            queue.Enqueue(value);
            while (queue.Count > max)
            {
                queue.Dequeue();
            }
        }
    }
}
