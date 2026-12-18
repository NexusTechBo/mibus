using FluentValidation;
using MiBus.Api.Http;
using MiBus.Application.Public;
using MiBus.Application.Tracking.Eta;
using MiBus.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace MiBus.Api.Public;

internal static class PublicEndpoints
{
    public const string Tag = "Public";
    public const int LinesMaxAgeSeconds = 60;
    public const int LineDetailMaxAgeSeconds = 300;
    public const int FareQuoteMaxAgeSeconds = 60;

    public static IEndpointRouteBuilder MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(PublicAccess.PathPrefix)
            .WithTags(Tag)
            .AllowAnonymous()
            .RequireRateLimiting(PublicAccess.RateLimitPolicy);

        group.MapGet("/lines", FindLinesAsync)
            .WithName("FindPublicLines")
            .WithSummary("Busca líneas cercanas o por texto")
            .WithDescription(
                "Anónimo. Envíe lat y lng (líneas con una ruta publicada a radiusM metros o menos; por defecto 800, máximo 2000, " +
                "ordenadas por distancia) o q (código o nombre de la línea, o nombre de un punto de referencia de sus rutas " +
                "publicadas); se pueden combinar. Sin paginación: máximo 50 líneas. distanceM es null cuando la búsqueda es solo " +
                "por texto; toName es el último punto de referencia de la ruta de ese sentido. ETag débil y Cache-Control public, " +
                "max-age=60.")
            .AddEndpointFilter(EntityTagFilter.Public(LinesMaxAgeSeconds))
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/arrivals", GetArrivalsAsync)
            .WithName("GetPublicArrivals")
            .WithSummary("Líneas cercanas con el próximo bus de cada sentido")
            .WithDescription(
                "Anónimo. lat y lng obligatorios, dentro del área de servicio; radiusM opcional (por defecto 800, máximo 2000). " +
                "Devuelve las 10 líneas con una ruta publicada más cercana, ordenadas por distancia, y por cada sentido cercano la " +
                "distancia a la ruta, el destino (toName), cuántos buses reportaron en los últimos 2 min y el próximo bus que viene " +
                "hacia el pasajero con su tiempo estimado. Si la ubicación en vivo no está disponible responde 200 con " +
                "liveAvailable false y busesInService y nextBus en null. Cache-Control: no-store.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/lines/{id:guid}", GetLineAsync)
            .WithName("GetPublicLine")
            .WithSummary("Devuelve una línea con sus rutas publicadas")
            .WithDescription(
                "Anónimo. Rutas publicadas por sentido con la geometría simplificada para mostrar y sus puntos de referencia, y " +
                "tarifas (fares): la vigente y, si hay, la programada, con montos en centavos por tramo y categoría (null = por " +
                "definir). 404 si la línea no existe, está inactiva o su central está suspendida. ETag débil y Cache-Control " +
                "public, max-age=300.")
            .AddEndpointFilter(EntityTagFilter.Public(LineDetailMaxAgeSeconds))
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/lines/{id:guid}/fare-quote", QuoteFareAsync)
            .WithName("QuotePublicFare")
            .WithSummary("Sugiere el tramo y el pasaje según dónde sube y baja el pasajero")
            .WithDescription(
                "Anónimo. fromLat y fromLng obligatorios; toLat y toLng opcionales (juntos). Usa la tarifa vigente: devuelve las " +
                "zonas que contienen cada punto (null si está fuera de toda zona) y el tramo con sus montos; sin destino, los " +
                "tramos posibles desde la zona de origen. Es una sugerencia: en la frontera entre zonas puede no ser exacta. " +
                "404 si la línea no es pública. Cache-Control public, max-age=60.")
            .AddEndpointFilter(EntityTagFilter.Public(FareQuoteMaxAgeSeconds))
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/lines/{id:guid}/buses", ListLiveBusesAsync)
            .WithName("ListPublicLineBuses")
            .WithSummary("Buses en servicio de una línea con su última posición")
            .WithDescription(
                "Anónimo. dir: Outbound o Inbound (sin dir, ambos sentidos). Los mismos datos que el evento BusMoved del hub: " +
                "posición, avance sobre la ruta (progressM de routeLengthM), velocidad promedio y ocupación (null si no hay dato " +
                "o tiene más de 20 min). 404 si la línea no es pública; 503 live-unavailable con Retry-After si la ubicación en " +
                "vivo no está disponible. Cache-Control: no-store.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/lines/{id:guid}/eta", GetEtaAsync)
            .WithName("GetPublicLineEta")
            .WithSummary("Estima cuánto tardan en llegar los buses que vienen hacia el pasajero")
            .WithDescription(
                "Anónimo. dir (Outbound o Inbound), lat y lng obligatorios, dentro del área de servicio. Proyecta al pasajero sobre la " +
                "ruta y devuelve hasta 5 buses que vienen detrás de él (reportaron en los últimos 2 min y no están a más de 300 m de la " +
                "ruta), con la distancia por la ruta y el tiempo estimado con su velocidad promedio reciente (entre 10 y 60 km/h). " +
                "Sin buses en servicio devuelve buses vacío y los datos de la ruta en null. 404 si la línea no es pública; 503 " +
                "live-unavailable con Retry-After si la ubicación en vivo no está disponible. Cache-Control: no-store.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Ok<PublicArrivalsResponse>> GetArrivalsAsync(
        PublicArrivalsService service,
        HttpResponse response,
        CancellationToken cancellationToken,
        double? lat = null,
        double? lng = null,
        int? radiusM = null)
    {
        response.Headers[HeaderNames.CacheControl] = "no-store";
        return TypedResults.Ok(await service.GetAsync(new PublicArrivalsQuery(lat, lng, radiusM), cancellationToken));
    }

    private static async Task<Results<Ok<LineEtaResponse>, NotFound>> GetEtaAsync(
        Guid id,
        EtaService service,
        HttpResponse response,
        CancellationToken cancellationToken,
        Direction? dir = null,
        double? lat = null,
        double? lng = null)
    {
        response.Headers[HeaderNames.CacheControl] = "no-store";
        return await service.GetAsync(id, new LineEtaQuery(dir, lat, lng), cancellationToken) is { } eta
            ? TypedResults.Ok(eta)
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<IReadOnlyList<PublicLiveBusResponse>>, NotFound>> ListLiveBusesAsync(
        Guid id,
        PublicLiveBusService service,
        HttpResponse response,
        CancellationToken cancellationToken,
        Direction? dir = null)
    {
        response.Headers[HeaderNames.CacheControl] = "no-store";
        return await service.ListAsync(id, dir, cancellationToken) is { } buses ? TypedResults.Ok(buses) : TypedResults.NotFound();
    }

    private static async Task<Ok<IReadOnlyList<PublicLineSummaryResponse>>> FindLinesAsync(
        PublicLineService service,
        IValidator<FindPublicLinesQuery> validator,
        CancellationToken cancellationToken,
        double? lat = null,
        double? lng = null,
        int? radiusM = null,
        string? q = null)
    {
        var query = new FindPublicLinesQuery(lat, lng, radiusM, q);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        return TypedResults.Ok(await service.FindAsync(query, cancellationToken));
    }

    private static async Task<Results<Ok<PublicFareQuoteResponse>, NotFound>> QuoteFareAsync(
        Guid id,
        PublicLineService service,
        IValidator<PublicFareQuoteQuery> validator,
        CancellationToken cancellationToken,
        double? fromLat = null,
        double? fromLng = null,
        double? toLat = null,
        double? toLng = null)
    {
        var query = new PublicFareQuoteQuery(fromLat, fromLng, toLat, toLng);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        return await service.QuoteAsync(id, query, cancellationToken) is { } quote ? TypedResults.Ok(quote) : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<PublicLineDetailResponse>, NotFound>> GetLineAsync(
        Guid id,
        PublicLineService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } line ? TypedResults.Ok(line) : TypedResults.NotFound();
}
