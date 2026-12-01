namespace MiBus.Application.Tracking;

/// <summary>Canal por el que llegó un lote de posiciones (la PoC mide ambos para elegir uno).</summary>
public enum PositionTransport
{
    /// <summary>Transporte C: <c>POST /driver/positions</c>.</summary>
    Http,

    /// <summary>Transporte A: método <c>SendPositions</c> del hub <c>/hubs/tracking</c>.</summary>
    Hub,
}
