using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Application.Common;
using MiBus.Application.Shifts;
using MiBus.Domain.Shifts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Shifts;

internal static class ShiftEndpoints
{
    public const string Tag = "Shifts";

    public static RouteGroupBuilder MapShiftEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/shifts").WithTags(Tag);

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListShifts")
            .WithSummary("Lista los turnos de la central")
            .WithDescription(
                "TenantAdmin y TenantOperator. Paginado (page, pageSize hasta 100), del más reciente al más antiguo. " +
                "Filtros: status, lineId, busId, driverId, from/to (inicio del turno, from incluido y to excluido) y q (interno, placa o chofer).")
            .ReadEndpoint();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetShift")
            .WithSummary("Devuelve un turno con sus vueltas")
            .ReadEndpoint();

        group.MapGet("/{id:guid}/track", TrackAsync)
            .WithName("GetShiftTrack")
            .WithSummary("Devuelve el rastro grabado de un turno o de una de sus vueltas")
            .WithDescription(
                "TenantAdmin y TenantOperator. Lee el historial de posiciones (90 días). tripId opcional (404 si la vuelta no es del turno), " +
                "since opcional con zona horaria (solo posiciones con recordedAt desde esa fecha; sin offset → 400) y simplifyM opcional entre 0 y 50 m (por defecto 5): " +
                "tolerancia de simplificación en metros. La línea tiene como máximo 5000 vértices; geometry es null sin al menos dos posiciones distintas.")
            .ReadEndpoint();

        group.MapPost(string.Empty, StartAsync)
            .WithName("StartShift")
            .WithSummary("Abre un turno por un chofer")
            .WithDescription(
                "TenantAdmin y TenantOperator. Mismas reglas que el inicio desde la app (license-expired, driver-unavailable, " +
                "driver-in-shift, bus-in-shift, bus-unavailable, no-published-route), sin relevo. Se audita como shift.created_by_central.")
            .WriteEndpoint<StartShiftRequest>(AuthPolicies.TenantStaff);

        group.MapPost("/{id:guid}/force-close", ForceCloseAsync)
            .WithName("ForceCloseShift")
            .WithSummary("Cierra a la fuerza un turno activo")
            .WithDescription(
                "TenantAdmin y TenantOperator. Cierra la vuelta en curso y deja el turno ForceClosed con la nota opcional " +
                "(auditado como shift.force_closed). 409 shift-closed si el turno ya terminó.")
            .WriteEndpoint<ForceCloseShiftRequest>(AuthPolicies.TenantStaff);

        return admin;
    }

    private static async Task<Ok<PagedResult<ShiftSummaryResponse>>> ListAsync(
        ShiftAdministrationService service,
        CancellationToken cancellationToken,
        ShiftStatus? status = null,
        Guid? busId = null,
        Guid? driverId = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        string? q = null,
        Guid? lineId = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            new ShiftListFilter(status, busId, driverId, from, to, q, lineId),
            PageRequest.Create(page, pageSize),
            cancellationToken));

    private static async Task<Results<Ok<ShiftDetailResponse>, NotFound>> GetAsync(
        Guid id,
        ShiftAdministrationService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } shift ? TypedResults.Ok(shift) : TypedResults.NotFound();

    private static async Task<Results<Ok<ShiftTrackResponse>, NotFound>> TrackAsync(
        Guid id,
        ShiftTrackService service,
        HttpRequest request,
        HttpResponse response,
        CancellationToken cancellationToken,
        Guid? tripId = null,
        DateTimeOffset? since = null,
        double? simplifyM = null)
    {
        response.Headers.CacheControl = "no-store";
        return await service.GetAsync(id, new ShiftTrackQuery(tripId, since, simplifyM, request.Query["since"].FirstOrDefault()), cancellationToken) is { } track
            ? TypedResults.Ok(track)
            : TypedResults.NotFound();
    }

    private static async Task<Created<ShiftDetailResponse>> StartAsync(
        StartShiftRequest request,
        ShiftAdministrationService service,
        CancellationToken cancellationToken)
    {
        var shift = await service.StartAsync(request, cancellationToken);
        return TypedResults.Created($"/admin/shifts/{shift.Id}", shift);
    }

    private static async Task<Results<Ok<ShiftDetailResponse>, NotFound>> ForceCloseAsync(
        Guid id,
        ForceCloseShiftRequest request,
        ShiftAdministrationService service,
        CancellationToken cancellationToken) =>
        await service.ForceCloseAsync(id, request, cancellationToken) is { } shift ? TypedResults.Ok(shift) : TypedResults.NotFound();
}
