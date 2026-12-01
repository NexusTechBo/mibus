using MiBus.Domain;

namespace MiBus.Application.Tracking;

public sealed record PositionSender(Guid TenantId, Guid BusId, Guid LineId, Direction Direction);
