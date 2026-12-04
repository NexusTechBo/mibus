using MiBus.Api.Administration;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Tracking;

internal static class LiveEndpoints
{
    public const string Tag = "Live";

    public static RouteGroupBuilder MapLiveEndpoints(this RouteGroupBuilder admin)
    {
        admin.MapGet("/live", ListAsync)
            .WithTags(Tag)
            .WithName("ListLiveBuses")
            .WithSummary("Buses de la central en servicio con su última posición")
            .WithDescription(
                "TenantAdmin y TenantOperator. Filtros opcionales lineId y dir. Además de los datos públicos incluye la distancia a " +
                "la ruta (offRouteM), cuándo se marcó la ocupación y llegó la posición, el turno, la vuelta, la línea y el chofer. " +
                "503 live-unavailable con Retry-After si la ubicación en vivo no está disponible.")
            .ReadEndpoint()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        return admin;
    }

    private static async Task<Ok<IReadOnlyList<AdminLiveBusResponse>>> ListAsync(
        AdminLiveService service,
        HttpResponse response,
        CancellationToken cancellationToken,
        Guid? lineId = null,
        Direction? dir = null)
    {
        response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(await service.ListAsync(lineId, dir, cancellationToken));
    }
}
