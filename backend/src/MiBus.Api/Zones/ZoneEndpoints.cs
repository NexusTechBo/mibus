using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Application.Common;
using MiBus.Application.Zones;
using MiBus.Domain.Zones;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace MiBus.Api.Zones;

internal static class ZoneEndpoints
{
    public const string Tag = "Zones";
    public const long MaxBodyBytes = 1024 * 1024;

    public static RouteGroupBuilder MapZoneEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/zones").WithTags(Tag).RequireAuthorization(AuthPolicies.TenantAdmin);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListZones")
            .WithSummary("Lista las zonas tarifarias de la central")
            .WithDescription(
                "Solo TenantAdmin. Paginado (page, pageSize hasta 100), con el polígono de cada zona para dibujarlas juntas. " +
                "Filtros: status y q (nombre). Las zonas se comparten entre las líneas de la central.")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetZone")
            .WithSummary("Devuelve una zona tarifaria")
            .WithDescription("Solo TenantAdmin.")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateZone")
            .WithSummary("Crea una zona tarifaria")
            .WithDescription(
                "Solo TenantAdmin. geometry es un GeoJSON Polygon sin huecos con posiciones [lng, lat] (3 a 2000 puntos) " +
                "dentro del área de servicio, sin cruces y de 1 ha a 1000 km². Nombre único entre las zonas activas. " +
                "422 business-rule si se superpone más de 1000 m² con otra zona activa de la central. No pide version.")
            .WriteEndpoint<CreateZoneRequest>()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateZone")
            .WithSummary("Cambia el nombre o el límite de una zona activa")
            .WithDescription(
                "Solo TenantAdmin. Mismas reglas que al crear. El cambio de límite aplica de inmediato a la sugerencia de tramo; " +
                "las tarifas publicadas conservan el nombre que tenía la zona al publicarlas. " +
                "Exige la version que devolvió el GET; si otro usuario modificó la zona antes, 409 concurrency-conflict sin cambiar nada.")
            .WriteEndpoint<UpdateZoneRequest>()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .WithName("ArchiveZone")
            .WithSummary("Archiva una zona")
            .WithDescription(
                "Solo TenantAdmin. Las zonas no se borran. No pide version. 409 si la usa un borrador de tarifas o una tarifa vigente o programada.")
            .WriteEndpoint();

        return admin;
    }

    private static async Task<Ok<PagedResult<ZoneResponse>>> ListAsync(
        ZoneService service,
        CancellationToken cancellationToken,
        ZoneStatus? status = null,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(status, q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<ZoneResponse>, NotFound>> GetAsync(
        Guid id,
        ZoneService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } zone ? TypedResults.Ok(zone) : TypedResults.NotFound();

    private static async Task<Created<ZoneResponse>> CreateAsync(
        CreateZoneRequest request,
        ZoneService service,
        CancellationToken cancellationToken)
    {
        var zone = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/zones/{zone.Id}", zone);
    }

    private static async Task<Results<Ok<ZoneResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateZoneRequest request,
        ZoneService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } zone ? TypedResults.Ok(zone) : TypedResults.NotFound();

    private static async Task<Results<Ok<ZoneResponse>, NotFound>> ArchiveAsync(
        Guid id,
        ZoneService service,
        CancellationToken cancellationToken) =>
        await service.ArchiveAsync(id, cancellationToken) is { } zone ? TypedResults.Ok(zone) : TypedResults.NotFound();
}
