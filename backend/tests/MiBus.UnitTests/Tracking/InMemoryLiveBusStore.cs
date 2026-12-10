using MiBus.Application.Tracking.Live;
using MiBus.Domain;

namespace MiBus.UnitTests.Tracking;

internal sealed class InMemoryLiveBusStore : ILiveBusStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, LiveBusState> _states = [];
    private readonly Dictionary<Guid, LiveOccupancy> _occupancy = [];
    private readonly Dictionary<Guid, Guid> _closedShifts = [];

    public bool Available { get; set; } = true;

    public int Writes { get; private set; }

    public Action? BeforeAccess { get; set; }

    public Task<LiveRead<LiveBusState?>> GetAsync(Guid busId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Available ? LiveRead<LiveBusState?>.Of(WithOccupancy(_states.GetValueOrDefault(busId))) : LiveRead<LiveBusState?>.Unavailable);
        }
    }

    public Task<LiveWrite> TryUpdatePositionAsync(LiveBusState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (_lock)
        {
            if (!Available)
            {
                return Task.FromResult(LiveWrite.Unavailable);
            }

            if (_closedShifts.TryGetValue(state.BusId, out var closed) && closed == state.ShiftId)
            {
                return Task.FromResult(LiveWrite.Stale);
            }

            Direction? movedFrom = null;
            if (_states.TryGetValue(state.BusId, out var current))
            {
                var stale = current.ShiftId == state.ShiftId
                    ? state.TripSequence < current.TripSequence
                        || (state.TripSequence == current.TripSequence && state.RecordedAt <= current.RecordedAt)
                    : state.RecordedAt <= current.RecordedAt;
                if (stale)
                {
                    return Task.FromResult(LiveWrite.Stale);
                }

                if (current.LineId == state.LineId && current.Direction != state.Direction)
                {
                    movedFrom = current.Direction;
                }
            }

            if (_occupancy.TryGetValue(state.BusId, out var occupancy) && occupancy.ShiftId != state.ShiftId)
            {
                _occupancy.Remove(state.BusId);
            }

            _closedShifts.Remove(state.BusId);
            _states[state.BusId] = state with { Occupancy = null, OccupancyAt = null };
            Writes++;
            var kept = _occupancy.GetValueOrDefault(state.BusId);
            return Task.FromResult(new LiveWrite(LiveWriteResult.Updated, movedFrom, kept?.Level, kept?.ReportedAt));
        }
    }

    public Task<bool> StartTripAsync(LiveTripStart trip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trip);
        BeforeAccess?.Invoke();
        lock (_lock)
        {
            if (!Available || !_states.TryGetValue(trip.BusId, out var current)
                || current.ShiftId != trip.ShiftId || current.TripSequence >= trip.TripSequence)
            {
                return Task.FromResult(false);
            }

            _states[trip.BusId] = current with
            {
                TripId = trip.TripId,
                TripSequence = trip.TripSequence,
                Direction = trip.Direction,
                RouteId = trip.RouteId,
                RouteLengthM = null,
                ProgressM = null,
                OffRouteM = null,
                AvgSpeedKmh = null,
                Samples = [],
            };
            return Task.FromResult(true);
        }
    }

    public Task<LiveBusRemoval?> RemoveAsync(Guid tenantId, Guid busId, Guid shiftId, Guid lineId, CancellationToken cancellationToken)
    {
        BeforeAccess?.Invoke();
        lock (_lock)
        {
            if (!Available)
            {
                return Task.FromResult<LiveBusRemoval?>(null);
            }

            var current = _states.GetValueOrDefault(busId);
            var occupancyShift = _occupancy.GetValueOrDefault(busId)?.ShiftId;
            if ((current is not null && current.ShiftId != shiftId) || (current is null && occupancyShift is { } other && other != shiftId))
            {
                return Task.FromResult<LiveBusRemoval?>(null);
            }

            _states.Remove(busId);
            _occupancy.Remove(busId);
            _closedShifts[busId] = shiftId;
            return Task.FromResult(current is null ? null : new LiveBusRemoval(busId, current.LineId, current.Direction));
        }
    }

    public Task<LiveBusState?> SetOccupancyAsync(LiveOccupancy occupancy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(occupancy);
        lock (_lock)
        {
            if (!Available
                || (_closedShifts.TryGetValue(occupancy.BusId, out var closed) && closed == occupancy.ShiftId)
                || (_states.TryGetValue(occupancy.BusId, out var current) && current.ShiftId != occupancy.ShiftId))
            {
                return Task.FromResult<LiveBusState?>(null);
            }

            _occupancy[occupancy.BusId] = occupancy;
            return Task.FromResult(WithOccupancy(_states.GetValueOrDefault(occupancy.BusId)));
        }
    }

    public Task<LiveRead<IReadOnlyList<LiveBusState>>> GetLineAsync(Guid lineId, Direction direction, CancellationToken cancellationToken) =>
        Read(state => state.LineId == lineId && state.Direction == direction);

    public async Task<LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>> GetLinesAsync(
        IReadOnlyList<LiveLineKey> lines,
        CancellationToken cancellationToken)
    {
        LineReads++;
        LineReadKeys.Add([.. lines]);
        if (LineReadGate is { } gate)
        {
            await gate.Task;
        }

        var results = new List<IReadOnlyList<LiveBusState>>();
        foreach (var line in lines)
        {
            var read = await Read(state => state.LineId == line.LineId && state.Direction == line.Direction);
            if (!read.IsAvailable)
            {
                return LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Unavailable;
            }

            results.Add(read.Value);
        }

        return LiveRead<IReadOnlyList<IReadOnlyList<LiveBusState>>>.Of(results);
    }

    public int LineReads { get; private set; }

    public List<IReadOnlyList<LiveLineKey>> LineReadKeys { get; } = [];

    public TaskCompletionSource? LineReadGate { get; set; }

    public Task<LiveRead<IReadOnlyList<LiveBusState>>> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Read(state => state.TenantId == tenantId);

    private Task<LiveRead<IReadOnlyList<LiveBusState>>> Read(Func<LiveBusState, bool> belongs)
    {
        lock (_lock)
        {
            if (!Available)
            {
                return Task.FromResult(LiveRead<IReadOnlyList<LiveBusState>>.Unavailable);
            }

            IReadOnlyList<LiveBusState> states = [.. _states.Values.Where(belongs).Select(state => WithOccupancy(state)!).OrderBy(state => state.BusId)];
            return Task.FromResult(LiveRead<IReadOnlyList<LiveBusState>>.Of(states));
        }
    }

    private LiveBusState? WithOccupancy(LiveBusState? state) =>
        state is not null && _occupancy.TryGetValue(state.BusId, out var occupancy) && occupancy.ShiftId == state.ShiftId
            ? state with { Occupancy = occupancy.Level, OccupancyAt = occupancy.ReportedAt }
            : state;
}
