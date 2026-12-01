using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

/// <summary>Difunde a los clientes interesados que un bus se movió (en la Api, por grupos de SignalR).</summary>
public interface IBusPositionNotifier
{
    /// <summary>Envía <paramref name="busMoved"/> a quienes miran la línea y sentido del bus.</summary>
    /// <param name="busMoved">Evento a difundir.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Tarea que termina cuando el evento quedó encolado para los clientes.</returns>
    Task NotifyBusMovedAsync(BusMoved busMoved, CancellationToken cancellationToken);
}
