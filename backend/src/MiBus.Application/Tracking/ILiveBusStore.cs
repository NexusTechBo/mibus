using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;

namespace MiBus.Application.Tracking;

/// <summary>
/// Estado vivo de los buses: última posición conocida de cada uno. En la PoC vive en memoria;
/// en el Hito 4 se implementa sobre Redis sin cambiar esta interfaz.
/// </summary>
public interface ILiveBusStore
{
    /// <summary>
    /// Guarda la posición solo si es más reciente (<c>recordedAt</c> estrictamente mayor) que la última
    /// conocida del bus. La comparación y el guardado son atómicos.
    /// </summary>
    /// <param name="tenantId">Central dueña del bus.</param>
    /// <param name="position">Nueva posición del bus.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns><see langword="true"/> si se guardó; <see langword="false"/> si era igual o más vieja.</returns>
    ValueTask<bool> TryUpdateAsync(Guid tenantId, BusMoved position, CancellationToken cancellationToken);

    /// <summary>Devuelve la última posición de cada bus de una línea y sentido (la "foto actual").</summary>
    /// <param name="lineId">Línea.</param>
    /// <param name="direction">Sentido.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Posiciones ordenadas por <c>busId</c>; vacío si no hay buses.</returns>
    ValueTask<IReadOnlyList<BusMoved>> GetLineSnapshotAsync(
        Guid lineId,
        Direction direction,
        CancellationToken cancellationToken);
}
