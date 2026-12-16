using MiBus.Api.Administration;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Fleet;

internal static class OwnerEndpoints
{
    public const string Tag = "Owners";

    public static RouteGroupBuilder MapOwnerEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/owners").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListOwners")
            .WithSummary("Lista los propietarios de la central")
            .WithDescription("Paginado (page, pageSize hasta 100). q busca por nombre o CI. busCount cuenta los buses no retirados.")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetOwner")
            .WithSummary("Devuelve un propietario con sus buses")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateOwner")
            .WithSummary("Registra un propietario")
            .WithDescription("Solo TenantAdmin. El CI es opcional y, si se envía, único en la central.")
            .WriteEndpoint<SaveOwnerRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateOwner")
            .WithSummary("Actualiza un propietario")
            .WithDescription(
                "Solo TenantAdmin. Exige la version que devolvió el GET; si otro usuario lo modificó antes, 409 concurrency-conflict.")
            .WriteEndpoint<UpdateOwnerRequest>();

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteOwner")
            .WithSummary("Elimina un propietario sin buses")
            .WithDescription("Solo TenantAdmin. Responde 409 si el propietario tiene buses, incluidos los dados de baja.")
            .WriteEndpoint();

        return admin;
    }

    private static async Task<Ok<PagedResult<OwnerResponse>>> ListAsync(
        OwnerService service,
        CancellationToken cancellationToken,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<OwnerDetailResponse>, NotFound>> GetAsync(
        Guid id,
        OwnerService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } owner ? TypedResults.Ok(owner) : TypedResults.NotFound();

    private static async Task<Created<OwnerDetailResponse>> CreateAsync(
        SaveOwnerRequest request,
        OwnerService service,
        CancellationToken cancellationToken)
    {
        var owner = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/owners/{owner.Id}", owner);
    }

    private static async Task<Results<Ok<OwnerDetailResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateOwnerRequest request,
        OwnerService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } owner ? TypedResults.Ok(owner) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        Guid id,
        OwnerService service,
        CancellationToken cancellationToken) =>
        await service.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();
}
