namespace MiBus.Application.Tracking.Contracts;

/// <summary>
/// Lote de posiciones enviado por el chofer. El envío normal y el reenvío tras un corte de señal
/// usan el mismo lote. La identidad del bus nunca viaja aquí: la pone el servidor desde la autenticación.
/// </summary>
/// <param name="SessionId">Identificador generado cada vez que arranca el servicio de ubicación del chofer.</param>
/// <param name="Positions">Entre 1 y 500 posiciones, ordenadas por <c>seq</c> de menor a mayor.</param>
public sealed record PositionBatch(Guid SessionId, IReadOnlyList<PositionDto> Positions);
