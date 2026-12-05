using MiBus.Api.Auth;
using MiBus.Api.Validation;
using MiBus.Application.Common;
using MiBus.Application.Shifts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Shifts;

internal static class DriverShiftEndpoints
{
    public const string Tag = "DriverShifts";

    public static IEndpointRouteBuilder MapDriverShiftEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/driver")
            .WithTags(Tag)
            .RequireAuthorization(AuthPolicies.Driver)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/me/assignment", GetAssignmentAsync)
            .WithName("GetDriverAssignment")
            .WithSummary("Datos del chofer para iniciar o retomar su turno")
            .WithDescription(
                "Devuelve el nombre y la licencia del chofer (licenseExpiringSoon desde 30 días antes del vencimiento, " +
                "fecha de Bolivia), su turno activo si lo tiene y el último bus que usó como sugerencia (solo si sigue activo). " +
                "Con turno activo agrega, desde el estado en vivo, neighbors (buses delante y detrás) y progress (avance en la " +
                "vuelta en curso; null si la última posición es de otra vuelta). routeEnds trae el origen y el destino de la ruta " +
                "publicada de cada sentido de la línea.");

        group.MapGet("/buses", ListBusesAsync)
            .WithName("ListDriverBuses")
            .WithSummary("Buses activos de la central para elegir al iniciar turno")
            .WithDescription(
                "Paginado (page, pageSize hasta 100). Filtro q: placa o número interno. inShift indica si otro chofer lo tiene en turno. " +
                "routeEnds trae el origen y el destino de la ruta publicada de cada sentido de la línea del bus.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/shifts", StartAsync)
            .WithName("StartDriverShift")
            .WithSummary("Inicia un turno del chofer con el bus y el sentido elegidos")
            .WithDescription(
                "La línea sale del bus y la primera vuelta usa la ruta publicada del sentido. Errores: 422 license-expired, " +
                "422 driver-unavailable, 409 driver-in-shift (shiftId), 409 bus-in-shift (internalNumber, driverName; " +
                "reenviar con takeover = true cierra ese turno como Replaced), 422 bus-unavailable, 422 no-published-route.")
            .WithRequestValidation<StartDriverShiftRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/shifts/{id:guid}", GetAsync)
            .WithName("GetDriverShift")
            .WithSummary("Devuelve un turno del chofer")
            .WithDescription(
                "404 si el turno no existe o es de otro chofer. routeEnds trae el origen y el destino de la ruta publicada de cada " +
                "sentido de la línea (nombres null si la ruta no tiene puntos de referencia).");

        group.MapPost("/shifts/{id:guid}/trips/switch-direction", SwitchDirectionAsync)
            .WithName("SwitchDriverShiftDirection")
            .WithSummary("Cierra la vuelta en curso y abre la del sentido indicado")
            .WithDescription(
                "Idempotente: si la vuelta en curso ya va en ese sentido no cambia nada. 409 shift-closed si el turno terminó; " +
                "422 no-published-route si el sentido no tiene ruta publicada.")
            .WithRequestValidation<SwitchDirectionRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/shifts/{id:guid}/end", EndAsync)
            .WithName("EndDriverShift")
            .WithSummary("Termina el turno del chofer")
            .WithDescription("Idempotente: si el turno ya terminó (por el chofer o por la central) devuelve su estado actual.");

        group.MapPut("/shifts/{id:guid}/occupancy", ReportOccupancyAsync)
            .WithName("ReportDriverShiftOccupancy")
            .WithSummary("Marca qué tan lleno va el bus")
            .WithDescription(
                "level: Empty (vacío), Seats (con asientos) o Full (lleno). Se guarda en el historial del turno y se difunde a los " +
                "pasajeros con la siguiente foto del bus; repetir el mismo nivel antes de 10 s no agrega otra fila. " +
                "404 si el turno no existe o es de otro chofer; 409 shift-closed si el turno terminó.")
            .WithRequestValidation<ReportOccupancyRequest>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/shifts", GetHistoryAsync)
            .WithName("ListDriverShifts")
            .WithSummary("Resumen y turnos del chofer en el período")
            .WithDescription(
                "period: Today (por defecto), Week (desde el lunes) o Month (desde el día 1), en fecha de Bolivia; " +
                "se escribe tal cual (otro valor, en minúsculas o numérico, responde 400). " +
                "Totales de turnos, vueltas y minutos; distanceKm es null mientras no se calcule la distancia. Lista paginada.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<Results<Ok<DriverAssignmentResponse>, NotFound>> GetAssignmentAsync(
        DriverShiftService service,
        CancellationToken cancellationToken) =>
        await service.GetAssignmentAsync(cancellationToken) is { } assignment ? TypedResults.Ok(assignment) : TypedResults.NotFound();

    private static async Task<Ok<PagedResult<DriverBusOptionResponse>>> ListBusesAsync(
        DriverShiftService service,
        CancellationToken cancellationToken,
        string? q = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListBusesAsync(q, PageRequest.Create(page, pageSize), cancellationToken));

    private static async Task<Created<DriverShiftResponse>> StartAsync(
        StartDriverShiftRequest request,
        DriverShiftService service,
        CancellationToken cancellationToken)
    {
        var shift = await service.StartAsync(request, cancellationToken);
        return TypedResults.Created($"/driver/shifts/{shift.Id}", shift);
    }

    private static async Task<Results<Ok<DriverShiftResponse>, NotFound>> GetAsync(
        Guid id,
        DriverShiftService service,
        CancellationToken cancellationToken) =>
        await service.GetAsync(id, cancellationToken) is { } shift ? TypedResults.Ok(shift) : TypedResults.NotFound();

    private static async Task<Results<Ok<DriverShiftResponse>, NotFound>> SwitchDirectionAsync(
        Guid id,
        SwitchDirectionRequest request,
        DriverShiftService service,
        CancellationToken cancellationToken) =>
        await service.SwitchDirectionAsync(id, request, cancellationToken) is { } shift ? TypedResults.Ok(shift) : TypedResults.NotFound();

    private static async Task<Results<Ok<DriverShiftResponse>, NotFound>> EndAsync(
        Guid id,
        DriverShiftService service,
        CancellationToken cancellationToken) =>
        await service.EndAsync(id, cancellationToken) is { } shift ? TypedResults.Ok(shift) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> ReportOccupancyAsync(
        Guid id,
        ReportOccupancyRequest request,
        DriverShiftService service,
        CancellationToken cancellationToken) =>
        await service.ReportOccupancyAsync(id, request, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Ok<DriverShiftHistoryResponse>> GetHistoryAsync(
        DriverShiftService service,
        HttpRequest request,
        CancellationToken cancellationToken,
        ShiftPeriod period = ShiftPeriod.Today,
        int? page = null,
        int? pageSize = null)
    {
        var raw = request.Query["period"].ToString();
        if (raw.Length > 0 && !Enum.GetNames<ShiftPeriod>().Contains(raw, StringComparer.Ordinal))
        {
            throw RequestErrors.Invalid("period", DriverShiftService.InvalidPeriodMessage);
        }

        return TypedResults.Ok(await service.GetHistoryAsync(period, PageRequest.Create(page, pageSize), cancellationToken));
    }
}
