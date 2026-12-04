namespace MiBus.Application.Tracking;

public sealed record PositionSender(Guid TenantId, Guid DriverId, Guid ShiftId, Guid BusId, Guid LineId);
