using System.ComponentModel;
using MiBus.Application.Tracking.Live;

namespace MiBus.Application.Tracking.Contracts;

[Description(
    "Avance del propio bus sobre la ruta de su vuelta en curso, con la posición más reciente que se conoce. " +
    "Descarte el valor si tripId no es la vuelta actual (posiciones enviadas antes de cambiar de sentido).")]
public sealed record BusProgress(
    Guid TripId,
    [property: Description("Metros recorridos desde el inicio de la ruta.")] int ProgressM,
    [property: Description("Largo total de la ruta, en metros.")] int RouteLengthM,
    [property: Description("Hora (UTC) de la posición proyectada.")] DateTimeOffset RecordedAt)
{
    public static BusProgress? From(LiveBusState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.ProgressM is not { } progress || state.RouteLengthM is not { } length)
        {
            return null;
        }

        var meters = (int)Math.Round(Math.Clamp(progress, 0, length), MidpointRounding.AwayFromZero);
        return new BusProgress(state.TripId, meters, length, state.RecordedAt);
    }
}
