using MiBus.Domain.Common;

namespace MiBus.Domain.Shifts;

public sealed class Shift : Entity, ITenantOwned
{
    public const int CloseNoteMaxLength = 500;

    private readonly List<Trip> _trips = [];

    private Shift()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid LineId { get; private set; }

    public Guid BusId { get; private set; }

    public Guid DriverId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public ShiftStatus Status { get; private set; }

    public Guid? StartedByUserId { get; private set; }

    public Guid? ClosedByUserId { get; private set; }

    public string? CloseNote { get; private set; }

    public IReadOnlyList<Trip> Trips => _trips;

    public bool IsActive => Status == ShiftStatus.Active;

    public Trip? CurrentTrip => IsActive ? _trips.Where(trip => trip.IsOpen).MaxBy(trip => trip.Sequence) : null;

    public static Shift Start(
        Guid lineId,
        Guid busId,
        Guid driverId,
        Direction direction,
        Guid routeId,
        DateTimeOffset startedAt,
        Guid? startedByUserId = null)
    {
        if (lineId == Guid.Empty || busId == Guid.Empty || driverId == Guid.Empty)
        {
            throw new DomainException("El turno necesita línea, bus y chofer.");
        }

        if (startedByUserId == Guid.Empty)
        {
            throw new DomainException("El usuario que abre el turno no es válido.");
        }

        var shift = new Shift
        {
            LineId = lineId,
            BusId = busId,
            DriverId = driverId,
            StartedAt = startedAt.ToUniversalTime(),
            Status = ShiftStatus.Active,
            StartedByUserId = startedByUserId,
        };
        shift._trips.Add(Trip.Open(shift, 1, direction, routeId, shift.StartedAt));
        return shift;
    }

    public bool SwitchDirection(Direction direction, Guid routeId, DateTimeOffset at)
    {
        EnsureActive();
        var current = CurrentTrip ?? throw new DomainException("El turno no tiene una vuelta en curso.");
        if (current.Direction == direction)
        {
            return false;
        }

        var switchedAt = Later(at.ToUniversalTime(), current.StartedAt);
        current.Close(switchedAt);
        _trips.Add(Trip.Open(this, _trips.Max(trip => trip.Sequence) + 1, direction, routeId, switchedAt));
        return true;
    }

    public bool End(DateTimeOffset at) => Close(ShiftStatus.Ended, at, closedByUserId: null, note: null);

    public bool ForceClose(DateTimeOffset at, Guid? closedByUserId, string? note)
    {
        if (closedByUserId == Guid.Empty)
        {
            throw new DomainException("El usuario que cierra el turno no es válido.");
        }

        return Close(ShiftStatus.ForceClosed, at, closedByUserId, DomainText.OptionalName(note, CloseNoteMaxLength, "la nota de cierre"));
    }

    public bool Replace(DateTimeOffset at, Guid? closedByUserId = null) =>
        Close(ShiftStatus.Replaced, at, closedByUserId, note: null);

    public bool AutoClose(DateTimeOffset at, string note) =>
        Close(ShiftStatus.AutoClosed, at, closedByUserId: null, DomainText.OptionalName(note, CloseNoteMaxLength, "la nota de cierre"));

    private bool Close(ShiftStatus status, DateTimeOffset at, Guid? closedByUserId, string? note)
    {
        if (!IsActive)
        {
            return false;
        }

        var endedAt = Later(at.ToUniversalTime(), StartedAt);
        foreach (var trip in _trips.Where(trip => trip.IsOpen))
        {
            trip.Close(endedAt);
        }

        Status = status;
        EndedAt = endedAt;
        ClosedByUserId = closedByUserId;
        CloseNote = note;
        return true;
    }

    private void EnsureActive()
    {
        if (!IsActive)
        {
            throw new DomainException("El turno ya terminó.");
        }
    }

    private static DateTimeOffset Later(DateTimeOffset value, DateTimeOffset minimum) => value < minimum ? minimum : value;
}
