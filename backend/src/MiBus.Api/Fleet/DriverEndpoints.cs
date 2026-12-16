using MiBus.Api.Administration;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Domain.Fleet;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Fleet;

internal static class DriverEndpoints
{
    public const string Tag = "Drivers";

    public static RouteGroupBuilder MapDriverEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/drivers").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListDrivers")
            .WithSummary("Lista los choferes de la central")
            .WithDescription(
                "Paginado (page, pageSize hasta 100). Filtros: status, q (nombre o CI) y licenseExpiresWithinDays " +
                "(licencias vencidas o que vencen en ese número de días, fecha de Bolivia; ordena por vencimiento).")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetDriver")
            .WithSummary("Devuelve un chofer con su celular vinculado")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateDriver")
            .WithSummary("Registra un chofer y genera su PIN")
            .WithDescription(
                "Solo TenantAdmin. Devuelve el PIN de 6 dígitos una sola vez: no se puede volver a consultar. " +
                "El CI se normaliza y es único en la central.")
            .WriteEndpoint<CreateDriverRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateDriver")
            .WithSummary("Actualiza un chofer")
            .WithDescription(
                "Solo TenantAdmin. Suspender (status = Suspended) cierra las sesiones del chofer. Exige la version que devolvió el GET; " +
                "si otro usuario modificó el chofer antes (también un login o la vinculación del celular), 409 concurrency-conflict.")
            .WriteEndpoint<UpdateDriverRequest>();

        group.MapPost("/{id:guid}/pin/reset", ResetPinAsync)
            .WithName("ResetDriverPin")
            .WithSummary("Genera un PIN nuevo para el chofer")
            .WithDescription("Solo TenantAdmin. Devuelve el PIN nuevo una sola vez y cierra las sesiones del chofer.")
            .WriteEndpoint();

        group.MapPost("/{id:guid}/device/unlink", UnlinkDeviceAsync)
            .WithName("UnlinkDriverDevice")
            .WithSummary("Desvincula el celular del chofer")
            .WithDescription("Solo TenantAdmin. Cierra las sesiones del chofer; el próximo login vincula el celular que use.")
            .WriteEndpoint();

        return admin;
    }

    private static async Task<Ok<PagedResult<DriverResponse>>> ListAsync(
        DriverService service,
        CancellationToken cancellationToken,
        DriverStatus? status = null,
        string? q = null,
        int? licenseExpiresWithinDays = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(status, q, licenseExpiresWithinDays, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<DriverDetailResponse>, NotFound>> GetAsync(
        Guid id,
        DriverService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } driver ? TypedResults.Ok(driver) : TypedResults.NotFound();

    private static async Task<Created<CreateDriverResponse>> CreateAsync(
        CreateDriverRequest request,
        DriverService service,
        CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/drivers/{created.Driver.Id}", created);
    }

    private static async Task<Results<Ok<DriverDetailResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateDriverRequest request,
        DriverService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } driver ? TypedResults.Ok(driver) : TypedResults.NotFound();

    private static async Task<Results<Ok<DriverPinResponse>, NotFound>> ResetPinAsync(
        Guid id,
        DriverService service,
        CancellationToken cancellationToken) =>
        await service.ResetPinAsync(id, cancellationToken) is { } pin ? TypedResults.Ok(pin) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> UnlinkDeviceAsync(
        Guid id,
        DriverService service,
        CancellationToken cancellationToken) =>
        await service.UnlinkDeviceAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();
}
