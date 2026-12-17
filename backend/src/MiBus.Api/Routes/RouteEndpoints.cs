using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Application.Common;
using MiBus.Application.Routes;
using MiBus.Domain;
using MiBus.Domain.Routes;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace MiBus.Api.Routes;

internal static class RouteEndpoints
{
    public const string Tag = "Routes";
    public const long MaxBodyBytes = 1024 * 1024;

    public static RouteGroupBuilder MapRouteEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/routes").WithTags(Tag).RequireAuthorization(AuthPolicies.TenantAdmin);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListRoutes")
            .WithSummary("Lista las rutas de la central")
            .WithDescription(
                "Solo TenantAdmin. Paginado (page, pageSize hasta 100), sin geometría. Filtros: lineId, direction, status " +
                "y q (código o nombre de la línea).")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetRoute")
            .WithSummary("Devuelve una ruta con su geometría completa")
            .WithDescription("Solo TenantAdmin. Incluye los puntos de referencia ordenados por avance y las advertencias.")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateRoute")
            .WithSummary("Crea el borrador de una ruta")
            .WithDescription(
                "Solo TenantAdmin. geometry es GeoJSON (LineString o Feature con LineString) con posiciones [lng, lat]. " +
                "2 a 5000 puntos dentro del área de servicio, saltos de hasta 1 km entre puntos y longitud entre 500 m y 100 km. " +
                "Cada punto de referencia debe estar a 150 m o menos de la ruta. 409 si la línea ya tiene un borrador en ese sentido.")
            .WriteEndpoint<CreateRouteRequest>()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapPost("/{id:guid}/draft", CreateDraftFromAsync)
            .WithName("CreateRouteDraftFrom")
            .WithSummary("Crea un borrador nuevo copiando una ruta publicada o archivada")
            .WithDescription("Solo TenantAdmin. Copia la geometría y los puntos de referencia. 409 si ya hay un borrador en ese sentido.")
            .WriteEndpoint();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateRoute")
            .WithSummary("Reemplaza la geometría y los puntos de referencia de un borrador")
            .WithDescription(
                "Solo TenantAdmin. Solo los borradores se modifican (409 conflict si la ruta está publicada o archivada). Exige el " +
                "rowVersion que devolvió el GET; si otro usuario modificó el borrador antes, 409 concurrency-conflict. Responde el " +
                "rowVersion nuevo.")
            .WriteEndpoint<UpdateRouteRequest>()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteRoute")
            .WithSummary("Elimina un borrador")
            .WithDescription(
                "Solo TenantAdmin. Exige ?rowVersion= con el valor que devolvió el GET; si otro usuario modificó el borrador antes, " +
                "409 concurrency-conflict. Borra también sus puntos de referencia. Las rutas publicadas o archivadas no se " +
                "eliminan (409 conflict).")
            .WriteEndpoint()
            .ProducesValidationProblem()
            .RequireQueryParameter(AdminEndpoints.RowVersionParameter);

        group.MapPost("/{id:guid}/publish", PublishAsync)
            .WithName("PublishRoute")
            .WithSummary("Publica un borrador")
            .WithDescription(
                "Solo TenantAdmin. Archiva la ruta publicada anterior de la misma línea y sentido en la misma transacción. " +
                "Exige el rowVersion que devolvió el GET; si otro usuario modificó el borrador antes, 409 concurrency-conflict; 409 " +
                "conflict si ya no es borrador. Devuelve la ruta publicada y sus advertencias (no impiden publicar).")
            .WriteEndpoint<PublishRouteRequest>();

        return admin;
    }

    private static async Task<Ok<PagedResult<RouteSummaryResponse>>> ListAsync(
        RouteService service,
        CancellationToken cancellationToken,
        Guid? lineId = null,
        Direction? direction = null,
        RouteStatus? status = null,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(lineId, direction, status, q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<RouteResponse>, NotFound>> GetAsync(
        Guid id,
        RouteService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } route ? TypedResults.Ok(route) : TypedResults.NotFound();

    private static async Task<Created<RouteResponse>> CreateAsync(
        CreateRouteRequest request,
        RouteService service,
        CancellationToken cancellationToken)
    {
        var route = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/routes/{route.Id}", route);
    }

    private static async Task<Results<Created<RouteResponse>, NotFound>> CreateDraftFromAsync(
        Guid id,
        RouteService service,
        CancellationToken cancellationToken) =>
        await service.CreateDraftFromAsync(id, cancellationToken) is { } draft
            ? TypedResults.Created($"/admin/routes/{draft.Id}", draft)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<RouteResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateRouteRequest request,
        RouteService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } route ? TypedResults.Ok(route) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        Guid id,
        uint? rowVersion,
        RouteService service,
        CancellationToken cancellationToken) =>
        await service.DeleteAsync(id, rowVersion, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<Ok<PublishRouteResponse>, NotFound>> PublishAsync(
        Guid id,
        PublishRouteRequest request,
        RouteService service,
        CancellationToken cancellationToken) =>
        await service.PublishAsync(id, request, cancellationToken) is { } published ? TypedResults.Ok(published) : TypedResults.NotFound();
}
