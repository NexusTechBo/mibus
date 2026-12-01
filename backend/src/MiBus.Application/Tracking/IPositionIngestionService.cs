using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

/// <summary>
/// Recepción de posiciones del chofer. Es la misma lógica para ambos transportes
/// (<c>POST /driver/positions</c> y <c>SendPositions</c> del hub).
/// </summary>
public interface IPositionIngestionService
{
    /// <summary>
    /// Valida el lote, descarta duplicados, rechaza posiciones inválidas, actualiza el estado vivo y
    /// difunde <see cref="BusMoved"/> si la posición más reciente aceptada es más nueva que la última conocida.
    /// </summary>
    /// <param name="sender">Identidad autenticada del emisor (nunca del payload).</param>
    /// <param name="batch">Lote recibido.</param>
    /// <param name="transport">Canal por el que llegó.</param>
    /// <param name="cancellationToken">
    /// Solo se respeta antes de empezar: una vez iniciado, el lote se procesa completo para no dejar
    /// el registro de duplicados y el estado vivo a medias.
    /// </param>
    /// <returns>Confirmación o errores de validación.</returns>
    Task<PositionIngestionOutcome> IngestAsync(
        PositionSender sender,
        PositionBatch batch,
        PositionTransport transport,
        CancellationToken cancellationToken);
}
