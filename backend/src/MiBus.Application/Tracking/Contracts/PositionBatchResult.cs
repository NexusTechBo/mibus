namespace MiBus.Application.Tracking.Contracts;

/// <summary>
/// Confirmación de un lote de posiciones. El chofer borra de su cola local las posiciones con
/// <c>seq</c> menor o igual a <c>lastSeq</c>, incluidas las rechazadas, para no reenviarlas en bucle.
/// </summary>
/// <param name="Accepted">Posiciones aceptadas (incluye las atrasadas, que se cuentan pero no se difunden).</param>
/// <param name="Duplicates">Posiciones descartadas por repetir un <c>(sessionId, seq)</c> ya recibido.</param>
/// <param name="Rejected">Posiciones rechazadas por fecha futura, coordenadas fuera de rango o precisión mayor a 50 m.</param>
/// <param name="LastSeq">Mayor <c>seq</c> procesado del lote.</param>
public sealed record PositionBatchResult(int Accepted, int Duplicates, int Rejected, long LastSeq);
