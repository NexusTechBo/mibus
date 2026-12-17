using MiBus.Api.Administration;
using MiBus.Application.Common;
using MiBus.Application.Fares;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;

namespace MiBus.Api.Fares;

internal static class FareEndpoints
{
    public const string Tag = "Fares";
    public const long MaxBodyBytes = 1024 * 1024;
    public const string RowVersionParameter = "rowVersion";

    public static RouteGroupBuilder MapFareEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/fares").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListFareTables")
            .WithSummary("Lista las versiones de tarifas de la central")
            .WithDescription(
                "TenantAdmin y TenantOperator. Paginado (page, pageSize hasta 100), sin la matriz. Filtros: lineId y q (código o " +
                "nombre de la línea). state indica la vigencia calculada: Draft, Current, Scheduled, Superseded o Archived.")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetFareTable")
            .WithSummary("Devuelve una versión de tarifas con su matriz completa")
            .WithDescription(
                "TenantAdmin y TenantOperator. Categorías, montos por tramo y categoría (centavos; null = por definir) y " +
                "advertencias. En las tarifas publicadas los nombres de zona son los que tenían al publicarse.")
            .ReadEndpoint();

        group.MapPost(string.Empty, CreateAsync)
            .WithName("CreateFareTable")
            .WithSummary("Crea el borrador de tarifas de una línea")
            .WithDescription(
                "Solo TenantAdmin. Con copyFromId copia categorías y montos fijos de otra versión (sin la vigencia). " +
                "409 si la línea ya tiene un borrador.")
            .WriteEndpoint<CreateFareTableRequest>();

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateFareTable")
            .WithSummary("Reemplaza la vigencia, las categorías y los montos de un borrador")
            .WithDescription(
                "Solo TenantAdmin. Tramos simétricos (A ↔ B = B ↔ A). General siempre es monto fijo; Student y Senior pueden ser " +
                "monto fijo por tramo o porcentaje de descuento (1–100, sin montos: se calculan al publicar). Montos de 1 a 10000 " +
                "centavos o null (por definir). effectiveFrom null = rige al publicar. 409 conflict si no es borrador. Exige el " +
                "rowVersion que devolvió el GET; si otro usuario modificó el borrador antes, 409 concurrency-conflict. Responde el " +
                "rowVersion nuevo.")
            .WriteEndpoint<UpdateFareTableRequest>()
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteFareTable")
            .WithSummary("Elimina un borrador de tarifas")
            .WithDescription(
                "Solo TenantAdmin. Exige ?rowVersion= con el valor que devolvió el GET; si otro usuario modificó el borrador antes, " +
                "409 concurrency-conflict. Borra también sus categorías y montos. Las tarifas publicadas o archivadas no se " +
                "eliminan (409 conflict).")
            .WriteEndpoint()
            .ProducesValidationProblem()
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                foreach (var parameter in operation.Parameters ?? [])
                {
                    if (parameter is OpenApiParameter { Name: RowVersionParameter } rowVersion)
                    {
                        rowVersion.Required = true;
                    }
                }

                return Task.CompletedTask;
            });

        group.MapPost("/{id:guid}/publish", PublishAsync)
            .WithName("PublishFareTable")
            .WithSummary("Publica un borrador de tarifas")
            .WithDescription(
                "Solo TenantAdmin. 422 si no hay tramos, falta la tarifa general de un tramo, una zona está archivada o la vigencia " +
                "es pasada. Calcula los descuentos (redondeados a 10 centavos, la mitad hacia arriba) y copia los nombres de zona. " +
                "409 conflict si ya no es borrador o si la línea ya tiene una tarifa programada. Exige el rowVersion que devolvió " +
                "el GET; si otro usuario modificó el borrador antes, 409 concurrency-conflict. Las advertencias no impiden publicar.")
            .WriteEndpoint<PublishFareTableRequest>();

        group.MapPost("/{id:guid}/archive", ArchiveAsync)
            .WithName("ArchiveFareTable")
            .WithSummary("Retira una tarifa programada que todavía no rige")
            .WithDescription(
                "Solo TenantAdmin. 409 si la tarifa no está programada: la vigente o una reemplazada se conservan como historial.")
            .WriteEndpoint();

        return admin;
    }

    private static async Task<Ok<PagedResult<FareTableSummaryResponse>>> ListAsync(
        FareService service,
        CancellationToken cancellationToken,
        Guid? lineId = null,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(lineId, q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Results<Ok<FareTableResponse>, NotFound>> GetAsync(
        Guid id,
        FareService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } table ? TypedResults.Ok(table) : TypedResults.NotFound();

    private static async Task<Created<FareTableResponse>> CreateAsync(
        CreateFareTableRequest request,
        FareService service,
        CancellationToken cancellationToken)
    {
        var table = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/fares/{table.Id}", table);
    }

    private static async Task<Results<Ok<FareTableResponse>, NotFound>> UpdateAsync(
        Guid id,
        UpdateFareTableRequest request,
        FareService service,
        CancellationToken cancellationToken) =>
        await service.UpdateAsync(id, request, cancellationToken) is { } table ? TypedResults.Ok(table) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        Guid id,
        uint? rowVersion,
        FareService service,
        CancellationToken cancellationToken) =>
        await service.DeleteAsync(id, rowVersion, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<Ok<PublishFareTableResponse>, NotFound>> PublishAsync(
        Guid id,
        PublishFareTableRequest request,
        FareService service,
        CancellationToken cancellationToken) =>
        await service.PublishAsync(id, request, cancellationToken) is { } published ? TypedResults.Ok(published) : TypedResults.NotFound();

    private static async Task<Results<Ok<FareTableResponse>, NotFound>> ArchiveAsync(
        Guid id,
        FareService service,
        CancellationToken cancellationToken) =>
        await service.ArchiveAsync(id, cancellationToken) is { } table ? TypedResults.Ok(table) : TypedResults.NotFound();
}
