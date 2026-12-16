using MiBus.Api.Administration;
using MiBus.Application.Common;
using MiBus.Application.Organization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Organization;

internal static class LineEndpoints
{
    public const string Tag = "Lines";

    public static RouteGroupBuilder MapLineEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/lines").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListLines")
            .WithSummary("Lista las líneas de la central")
            .WithDescription("Paginado (page, pageSize hasta 100). q busca por código o nombre; active filtra por estado.")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetLine")
            .WithSummary("Devuelve una línea de la central")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateLine")
            .WithSummary("Registra una línea")
            .WithDescription("Solo TenantAdmin. El código se normaliza (mayúsculas, sin espacios) y es único en la central; color #RRGGBB.")
            .WriteEndpoint<CreateLineRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateLine")
            .WithSummary("Actualiza una línea")
            .WithDescription(
                "Solo TenantAdmin. Las líneas no se borran: se desactivan con active = false (409 line-has-active-shifts si tiene turnos activos). " +
                "Exige la version que devolvió el GET; si otro usuario modificó la línea antes, 409 concurrency-conflict.")
            .WriteEndpoint<UpdateLineRequest>();

        return admin;
    }

    private static async Task<Ok<PagedResult<LineResponse>>> ListAsync(
        LineService service,
        CancellationToken cancellationToken,
        string? q = null,
        bool? active = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(q, active, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<LineResponse>, NotFound>> GetAsync(
        Guid id,
        LineService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } line ? TypedResults.Ok(line) : TypedResults.NotFound();

    private static async Task<Created<LineResponse>> CreateAsync(
        CreateLineRequest request,
        LineService service,
        CancellationToken cancellationToken)
    {
        var line = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/lines/{line.Id}", line);
    }

    private static async Task<Results<Ok<LineResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateLineRequest request,
        LineService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } line ? TypedResults.Ok(line) : TypedResults.NotFound();
}
