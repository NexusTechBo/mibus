using MiBus.Api.Administration;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Domain.Fleet;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Fleet;

internal static class BusEndpoints
{
    public const string Tag = "Buses";

    public static RouteGroupBuilder MapBusEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/buses").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListBuses")
            .WithSummary("Lista los buses de la central")
            .WithDescription("Paginado (page, pageSize hasta 100). Filtros: lineId, status y q (placa o número interno).")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetBus")
            .WithSummary("Devuelve un bus de la central")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateBus")
            .WithSummary("Registra un bus")
            .WithDescription(
                "Solo TenantAdmin. Placa única entre los buses no retirados y número interno único por línea. " +
                "El estado inicial puede ser Active o Workshop.")
            .WriteEndpoint<SaveBusRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateBus")
            .WithSummary("Actualiza un bus")
            .WithDescription(
                "Solo TenantAdmin. Los buses no se borran: se dan de baja con status = Retired, que es definitivo " +
                "(un bus retirado ya no se puede modificar y libera su placa y su número interno). Exige la version que devolvió el GET; si otro usuario modificó el bus antes, " +
                "409 concurrency-conflict.")
            .WriteEndpoint<UpdateBusRequest>();

        return admin;
    }

    private static async Task<Ok<PagedResult<BusResponse>>> ListAsync(
        BusService service,
        CancellationToken cancellationToken,
        Guid? lineId = null,
        BusStatus? status = null,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(lineId, status, q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<BusResponse>, NotFound>> GetAsync(
        Guid id,
        BusService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } bus ? TypedResults.Ok(bus) : TypedResults.NotFound();

    private static async Task<Created<BusResponse>> CreateAsync(
        SaveBusRequest request,
        BusService service,
        CancellationToken cancellationToken)
    {
        var bus = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/buses/{bus.Id}", bus);
    }

    private static async Task<Results<Ok<BusResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateBusRequest request,
        BusService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } bus ? TypedResults.Ok(bus) : TypedResults.NotFound();
}
