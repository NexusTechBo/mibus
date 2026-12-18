using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Api.Http;
using MiBus.Application.Alerts;
using MiBus.Application.Common;
using MiBus.Domain.Alerts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Alerts;

internal static class AlertEndpoints
{
    public const string Tag = "Alerts";

    public static RouteGroupBuilder MapAlertEndpoints(this RouteGroupBuilder admin)
    {
        var alerts = admin.MapGroup("/alerts").WithTags(Tag);

        alerts.MapGet(string.Empty, ListAsync)
            .WithName("ListAlerts")
            .WithSummary("Lista las alertas de la central")
            .WithDescription(
                "TenantAdmin y TenantOperator. Paginado (page, pageSize hasta 100), de la más reciente a la más antigua (openedAt). " +
                "Filtros: status (Open o Closed), type, lineId, busId, acknowledged, from/to (openedAt; from incluido y to excluido, " +
                "con zona horaria obligatoria: sin offset → 400) y q (interno, placa o chofer). ETag débil con Cache-Control " +
                "private, no-cache: el panel lo consulta cada 15 s con If-None-Match y recibe 304 si nada cambió.")
            .AddEndpointFilter(EntityTagFilter.Private())
            .ReadEndpoint()
            .Produces(StatusCodes.Status304NotModified);

        alerts.MapGet("/summary", SummaryAsync)
            .WithName("GetAlertSummary")
            .WithSummary("Cuenta las alertas abiertas")
            .WithDescription(
                "TenantAdmin y TenantOperator. Alertas abiertas de la central o de lineId: total, sin atender y por tipo. " +
                "ETag débil con Cache-Control private, no-cache (304 si nada cambió).")
            .AddEndpointFilter(EntityTagFilter.Private())
            .ReadEndpoint()
            .Produces(StatusCodes.Status304NotModified);

        alerts.MapGet("/{id:guid}", GetAsync)
            .WithName("GetAlert")
            .WithSummary("Devuelve una alerta")
            .WithDescription("TenantAdmin y TenantOperator. 404 si no existe o es de otra central.")
            .ReadEndpoint();

        alerts.MapPost("/{id:guid}/acknowledge", AcknowledgeAsync)
            .WithName("AcknowledgeAlert")
            .WithSummary("Marca una alerta como atendida")
            .WithDescription(
                "TenantAdmin y TenantOperator. Guarda quién, cuándo y la nota opcional (hasta 500 caracteres); no cierra la alerta: " +
                "se cierra sola cuando la condición desaparece o termina el turno. También se puede atender una alerta ya cerrada. " +
                "Una sola vez: si ya estaba atendida responde 409 conflict («Ya la atendió …») sin cambiar nada. Se audita como " +
                "alert.acknowledged.")
            .WriteEndpoint<AcknowledgeAlertRequest>(AuthPolicies.TenantStaff);

        var settings = admin.MapGroup("/alert-settings").WithTags(Tag);

        settings.MapGet(string.Empty, GetSettingsAsync)
            .WithName("GetAlertSettings")
            .WithSummary("Devuelve los umbrales de alertas de la central")
            .WithDescription(
                "TenantAdmin y TenantOperator. Si la central no los configuró, los valores por defecto (fuera de ruta: 300 m durante " +
                "3 min; detenido: 10 min a más de 300 m de los extremos; sin señal: 2 min) con version 0.")
            .ReadEndpoint();

        settings.MapPut(string.Empty, UpdateSettingsAsync)
            .WithName("UpdateAlertSettings")
            .WithSummary("Cambia los umbrales de alertas de la central")
            .WithDescription(
                "Solo TenantAdmin. Rangos: offRouteM 100–2000, offRouteMinutes 1–30, stoppedMinutes 3–60, terminalRadiusM 100–1000, " +
                "noSignalMinutes 1–30. Exige la version que devolvió el GET (0 la primera vez); si otro usuario los cambió antes, " +
                "409 concurrency-conflict sin cambiar nada. Aplica desde la siguiente pasada del Worker. Se audita como " +
                "alert_settings.updated.")
            .WriteEndpoint<UpdateAlertSettingsRequest>();

        return admin;
    }

    private static async Task<Ok<PagedResult<AlertResponse>>> ListAsync(
        AlertService service,
        HttpRequest request,
        CancellationToken cancellationToken,
        AlertStatus? status = null,
        AlertType? type = null,
        Guid? lineId = null,
        Guid? busId = null,
        bool? acknowledged = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            new AlertListQuery(
                status,
                type,
                lineId,
                busId,
                acknowledged,
                from,
                to,
                q,
                request.Query["from"].FirstOrDefault(),
                request.Query["to"].FirstOrDefault()),
            PageRequest.Create(page, pageSize),
            cancellationToken));

    private static async Task<Ok<AlertSummaryResponse>> SummaryAsync(
        AlertService service,
        CancellationToken cancellationToken,
        Guid? lineId = null) =>
        TypedResults.Ok(await service.SummaryAsync(lineId, cancellationToken));

    private static async Task<Results<Ok<AlertResponse>, NotFound>> GetAsync(
        Guid id,
        AlertService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } alert ? TypedResults.Ok(alert) : TypedResults.NotFound();

    private static async Task<Results<Ok<AlertResponse>, NotFound>> AcknowledgeAsync(
        Guid id,
        AcknowledgeAlertRequest request,
        AlertService service,
        CancellationToken cancellationToken) =>
        await service.AcknowledgeAsync(id, request, cancellationToken) is { } alert ? TypedResults.Ok(alert) : TypedResults.NotFound();

    private static async Task<Ok<AlertSettingsResponse>> GetSettingsAsync(
        AlertSettingsService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.GetAsync(cancellationToken));

    private static async Task<Ok<AlertSettingsResponse>> UpdateSettingsAsync(
        UpdateAlertSettingsRequest request,
        AlertSettingsService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateAsync(request, cancellationToken));
}
