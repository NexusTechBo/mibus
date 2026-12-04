using MiBus.Domain.Common;

namespace MiBus.Domain.Shifts;

public sealed class Trip : Entity, ITenantOwned
{
    private Trip()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid ShiftId { get; private set; }

    public int Sequence { get; private set; }

    public Direction Direction { get; private set; }

    public Guid RouteId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public int? DistanceM { get; private set; }

    public bool IsOpen => EndedAt is null;

    internal static Trip Open(Shift shift, int sequence, Direction direction, Guid routeId, DateTimeOffset startedAt)
    {
        if (!Enum.IsDefined(direction))
        {
            throw new DomainException("El sentido de la vuelta no es válido.");
        }

        if (routeId == Guid.Empty)
        {
            throw new DomainException("La vuelta necesita la ruta publicada del sentido.");
        }

        return new Trip
        {
            TenantId = shift.TenantId,
            ShiftId = shift.Id,
            Sequence = sequence,
            Direction = direction,
            RouteId = routeId,
            StartedAt = startedAt,
        };
    }

    internal void Close(DateTimeOffset endedAt)
    {
        if (EndedAt is null)
        {
            EndedAt = endedAt < StartedAt ? StartedAt : endedAt;
        }
    }
}
