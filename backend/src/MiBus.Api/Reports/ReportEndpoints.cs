using MiBus.Api.Administration;
using MiBus.Api.Http;
using MiBus.Application.Reports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.OpenApi;

namespace MiBus.Api.Reports;

internal static class ReportEndpoints
{
    public const string Tag = "Reports";

    public static RouteGroupBuilder MapReportEndpoints(this RouteGroupBuilder admin)
    {
        var reports = admin.MapGroup("/reports").WithTags(Tag);

        reports.MapGet("/operations", GetOperationsAsync)
            .WithName("GetOperationsReport")
            .WithSummary("Reporte de operación de un periodo")
            .WithDescription(
                "TenantAdmin y TenantOperator. from y to son fechas de La Paz (YYYY-MM-DD), ambas incluidas; to no puede ser posterior a " +
                "hoy y el periodo tiene como máximo 92 días (si no, 400). lineId opcional: sin él, toda la central; una línea que no existe " +
                "o es de otra central → 404. Vueltas completas (≥ 80 % del recorrido dentro de la ruta) e incompletas, horas en ruta, km, " +
                "frecuencia por franja (mediana de las separaciones al pasar por el punto medio), tiempos de vuelta, por día, por bus, " +
                "por chofer y alertas. Cada vuelta cuenta en el día en que empezó.")
            .ReadEndpoint()
            .ProducesProblem(StatusCodes.Status404NotFound);

        reports.MapGet("/operations/export", ExportOperationsAsync)
            .WithName("ExportOperationsReport")
            .WithSummary("Exporta el reporte de operación a Excel")
            .WithDescription(
                "TenantAdmin y TenantOperator. Los mismos parámetros y reglas que /admin/reports/operations. Devuelve un .xlsx con las " +
                "hojas Resumen, Por día, Frecuencia, Por bus y Por chofer (números como celdas numéricas y fechas de La Paz), como " +
                "adjunto operacion_{línea o todas}_{desde}_{hasta}.xlsx.")
            .Produces(StatusCodes.Status200OK, contentType: ReportFile.XlsxContentType)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                if (operation.Responses?.TryGetValue("200", out var ok) == true && ok is OpenApiResponse response)
                {
                    response.Content = new Dictionary<string, IOpenApiMediaType>
                    {
                        [ReportFile.XlsxContentType] = new OpenApiMediaType { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } },
                    };
                }

                return Task.CompletedTask;
            })
            .ReadEndpoint()
            .ProducesProblem(StatusCodes.Status404NotFound);

        reports.MapGet("/today", GetTodayAsync)
            .WithName("GetTodayReport")
            .WithSummary("Vueltas de hoy por bus")
            .WithDescription(
                "TenantAdmin y TenantOperator. Vueltas que empezaron hoy (día de La Paz) en la central o en lineId: completas, " +
                "incompletas y pendientes (en curso o sin medir: el Worker las mide unos 35 min después de cerrarse), en total y por " +
                "bus. 404 si lineId no es una línea de la central. ETag débil con Cache-Control private, no-cache (304 si nada cambió).")
            .AddEndpointFilter(EntityTagFilter.Private())
            .ReadEndpoint()
            .Produces(StatusCodes.Status304NotModified);

        return admin;
    }

    private static async Task<Results<Ok<OperationsReportResponse>, NotFound>> GetOperationsAsync(
        DateOnly from,
        DateOnly to,
        OperationsReportService service,
        CancellationToken cancellationToken,
        Guid? lineId = null) =>
        await service.GetAsync(new OperationsReportQuery(from, to, lineId), cancellationToken) is { } report
            ? TypedResults.Ok(report)
            : TypedResults.NotFound();

    private static async Task<Results<FileContentHttpResult, NotFound>> ExportOperationsAsync(
        DateOnly from,
        DateOnly to,
        OperationsReportService service,
        CancellationToken cancellationToken,
        Guid? lineId = null) =>
        await service.ExportAsync(new OperationsReportQuery(from, to, lineId), cancellationToken) is { } file
            ? TypedResults.File(file.Content, ReportFile.XlsxContentType, file.FileName)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<TodayReportResponse>, NotFound>> GetTodayAsync(
        TodayReportService service,
        CancellationToken cancellationToken,
        Guid? lineId = null) =>
        await service.GetAsync(lineId, cancellationToken) is { } report
            ? TypedResults.Ok(report)
            : TypedResults.NotFound();
}
