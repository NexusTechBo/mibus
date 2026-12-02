using FluentValidation;
using MiBus.Application.Public;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Public;

internal static class PublicEndpoints
{
    public const string Tag = "Public";
    public const int LinesMaxAgeSeconds = 60;
    public const int LineDetailMaxAgeSeconds = 300;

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
                "ordenadas por distancia) o q (código o nombre de la línea); se pueden combinar. Sin paginación: máximo 50 líneas. " +
                "distanceM es null cuando la búsqueda es solo por texto. ETag débil y Cache-Control public, max-age=60.")
            .AddEndpointFilter(new PublicCacheFilter(LinesMaxAgeSeconds))
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/lines/{id:guid}", GetLineAsync)
            .WithName("GetPublicLine")
            .WithSummary("Devuelve una línea con sus rutas publicadas")
            .WithDescription(
                "Anónimo. Rutas publicadas por sentido con la geometría simplificada para mostrar y sus puntos de referencia. " +
                "404 si la línea no existe, está inactiva o su central está suspendida. ETag débil y Cache-Control public, max-age=300.")
            .AddEndpointFilter(new PublicCacheFilter(LineDetailMaxAgeSeconds))
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return app;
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

    private static async Task<Results<Ok<PublicLineDetailResponse>, NotFound>> GetLineAsync(
        Guid id,
        PublicLineService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } line ? TypedResults.Ok(line) : TypedResults.NotFound();
}
