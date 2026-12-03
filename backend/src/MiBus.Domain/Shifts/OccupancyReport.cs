using MiBus.Domain.Common;

namespace MiBus.Domain.Shifts;

public sealed class OccupancyReport : Entity, ITenantOwned
{
    private OccupancyReport()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid ShiftId { get; private set; }

    public OccupancyLevel Level { get; private set; }

    public DateTimeOffset ReportedAt { get; private set; }

    public static OccupancyReport Report(Shift shift, OccupancyLevel level, DateTimeOffset reportedAt)
    {
        ArgumentNullException.ThrowIfNull(shift);
        if (!shift.IsActive)
        {
            throw new DomainException("Solo se puede marcar la ocupación de un turno activo.");
        }

        if (!Enum.IsDefined(level))
        {
            throw new DomainException("El nivel de ocupación no es válido.");
        }

        return new OccupancyReport
        {
            TenantId = shift.TenantId,
            ShiftId = shift.Id,
            Level = level,
            ReportedAt = reportedAt.ToUniversalTime(),
        };
    }
}
