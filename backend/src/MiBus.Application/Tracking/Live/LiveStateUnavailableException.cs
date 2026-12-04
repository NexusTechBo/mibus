namespace MiBus.Application.Tracking.Live;

public sealed class LiveStateUnavailableException()
    : Exception("La ubicación en vivo no está disponible en este momento. Intente de nuevo en unos segundos.");
