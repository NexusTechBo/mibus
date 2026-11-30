using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

/// <summary>Detalle de un lote ya procesado, para observadores como las estadísticas de la PoC.</summary>
/// <param name="Sender">Identidad autenticada del emisor.</param>
/// <param name="Transport">Canal por el que llegó el lote.</param>
/// <param name="SessionId">Sesión del chofer.</param>
/// <param name="ReceivedAt">Instante UTC en que el servidor recibió el lote.</param>
/// <param name="Positions">Resultado de cada posición, en el orden del lote.</param>
public sealed record ProcessedBatch(
    PositionSender Sender,
    PositionTransport Transport,
    Guid SessionId,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ProcessedPosition> Positions);

/// <summary>Resultado de una posición del lote.</summary>
/// <param name="Position">
/// Posición tal como la conserva el servidor: si fue aceptada, con <c>speedKmh</c>/<c>heading</c> fuera de
/// rango ya reemplazados por <see langword="null"/>; si no, tal como llegó.
/// </param>
/// <param name="Outcome">Aceptada, duplicada o rechazada (con el motivo).</param>
/// <param name="Broadcast">Si se difundió como <see cref="BusMoved"/>.</param>
/// <param name="SanitizedFields">Campos opcionales descartados por estar fuera de rango (0, 1 o 2).</param>
public sealed record ProcessedPosition(
    PositionDto Position,
    PositionOutcome Outcome,
    bool Broadcast,
    int SanitizedFields = 0);
