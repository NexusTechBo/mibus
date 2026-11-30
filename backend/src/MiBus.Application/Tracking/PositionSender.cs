using MiBus.Domain;

namespace MiBus.Application.Tracking;

/// <summary>
/// Identidad de quien envía posiciones. La construye la Api desde la autenticación
/// (claims <c>tenant_id</c>, <c>bus_id</c>, <c>line_id</c>, <c>direction</c>); nunca se toma del payload.
/// </summary>
/// <param name="TenantId">Central dueña del bus.</param>
/// <param name="BusId">Bus que reporta.</param>
/// <param name="LineId">Línea del bus.</param>
/// <param name="Direction">Sentido en que circula.</param>
public sealed record PositionSender(Guid TenantId, Guid BusId, Guid LineId, Direction Direction);
