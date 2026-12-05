using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Common;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Shifts;

public sealed record ShiftBusResponse(Guid Id, string InternalNumber, string Plate);

public sealed record ShiftLineResponse(Guid Id, string Code, string Name);

public sealed record ShiftDriverResponse(Guid Id, string FullName);

public sealed record CurrentTripResponse(Guid Id, int Sequence, Direction Direction, Guid RouteId, DateTimeOffset StartedAt);

public sealed record ShiftTripResponse(
    Guid Id,
    int Sequence,
    Direction Direction,
    Guid RouteId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int? DistanceM);

public sealed record DriverShiftResponse(
    Guid Id,
    ShiftStatus Status,
    ShiftBusResponse Bus,
    ShiftLineResponse Line,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    [property: Description("Vuelta en curso; null si el turno terminó.")] CurrentTripResponse? CurrentTrip,
    int TripCount,
    [property: Description("Última ocupación marcada por el chofer en este turno; null si todavía no la marcó.")] ShiftOccupancyResponse? Occupancy,
    [property: Description(RouteEndResponse.ListDescription)] IReadOnlyList<RouteEndResponse> RouteEnds);

[Description("Extremos de la ruta publicada de un sentido de la línea, para mostrar \"Ida a La Cancha\" o \"hacia Cala Cala\".")]
public sealed record RouteEndResponse(
    Direction Direction,
    [property: Description("Primer punto de referencia de la ruta (origen); null si la ruta no tiene puntos de referencia.")] string? FromName,
    [property: Description("Último punto de referencia de la ruta (destino); null si la ruta no tiene puntos de referencia.")] string? ToName)
{
    public const string ListDescription =
        "Extremos de la ruta publicada de cada sentido de la línea (Outbound primero); un sentido sin ruta publicada no aparece.";
}

public sealed record ShiftOccupancyResponse(OccupancyLevel Level, DateTimeOffset ReportedAt);

public sealed record AssignedDriverResponse(
    string Name,
    DateOnly LicenseExpiresOn,
    [property: Description("La licencia vence en 30 días o menos (o ya venció).")] bool LicenseExpiringSoon,
    [property: Description("La licencia ya venció (fecha de Bolivia): no se puede iniciar turno.")] bool LicenseExpired);

public sealed record DriverBusOptionResponse(
    Guid Id,
    string InternalNumber,
    string Plate,
    Guid LineId,
    string LineCode,
    [property: Description("El bus tiene un turno activo (también cuando es el turno del propio chofer).")] bool InShift,
    [property: Description(RouteEndResponse.ListDescription)] IReadOnlyList<RouteEndResponse> RouteEnds);

public sealed record DriverAssignmentResponse(
    AssignedDriverResponse Driver,
    DriverShiftResponse? ActiveShift,
    [property: Description("El último bus que usó el chofer, si sigue activo.")] DriverBusOptionResponse? SuggestedBus,
    [property: Description("Buses delante y detrás en la ruta; null sin turno activo, sin avance sobre la ruta o si la ubicación en vivo no está disponible.")]
    BusNeighbors? Neighbors = null,
    [property: Description(
        "Avance del bus en la vuelta en curso según el estado en vivo; null sin turno activo, si la última posición no es de la " +
        "vuelta en curso, sin avance sobre la ruta o si la ubicación en vivo no está disponible.")]
    BusProgress? Progress = null);

public sealed record DriverShiftSummaryResponse(
    Guid Id,
    ShiftStatus Status,
    ShiftBusResponse Bus,
    ShiftLineResponse Line,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int TripCount,
    int DurationMinutes,
    [property: Description("Kilómetros recorridos; null mientras no se calcule la distancia de las vueltas.")] double? DistanceKm);

public sealed record DriverShiftTotalsResponse(int Shifts, int Trips, int DurationMinutes, double? DistanceKm);

public sealed record DriverShiftHistoryResponse(
    ShiftPeriod Period,
    [property: Description("Inicio del período en UTC (medianoche de Bolivia).")] DateTimeOffset From,
    DriverShiftTotalsResponse Totals,
    PagedResult<DriverShiftSummaryResponse> Shifts);

public sealed record ShiftSummaryResponse(
    Guid Id,
    ShiftStatus Status,
    ShiftBusResponse Bus,
    ShiftLineResponse Line,
    ShiftDriverResponse Driver,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    [property: Description("Sentido de la vuelta en curso; null si el turno terminó.")] Direction? CurrentDirection,
    int TripCount);

public sealed record ShiftDetailResponse(
    Guid Id,
    ShiftStatus Status,
    ShiftBusResponse Bus,
    ShiftLineResponse Line,
    ShiftDriverResponse Driver,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    Guid? StartedByUserId,
    Guid? ClosedByUserId,
    string? CloseNote,
    IReadOnlyList<ShiftTripResponse> Trips);

public enum ShiftPeriod
{
    Today,

    Week,

    Month,
}

public sealed record StartDriverShiftRequest(
    Guid BusId,
    Direction Direction,
    [property: Description("true para relevar al chofer que tiene el bus en turno (cierra su turno como Replaced).")] bool Takeover = false);

public sealed record SwitchDirectionRequest(Direction Direction);

public sealed record StartShiftRequest(Guid DriverId, Guid BusId, Direction Direction);

public sealed record ForceCloseShiftRequest(string? Note = null);

public sealed record ReportOccupancyRequest([property: Description("Empty (vacío), Seats (con asientos) o Full (lleno).")] OccupancyLevel Level);

public sealed class StartDriverShiftRequestValidator : AbstractValidator<StartDriverShiftRequest>
{
    public StartDriverShiftRequestValidator()
    {
        RuleFor(r => r.BusId).NotEmpty().WithMessage("Seleccione el bus.");
        RuleFor(r => r.Direction).IsInEnum().WithMessage(ShiftMessages.InvalidDirection);
    }
}

public sealed class SwitchDirectionRequestValidator : AbstractValidator<SwitchDirectionRequest>
{
    public SwitchDirectionRequestValidator()
    {
        RuleFor(r => r.Direction).IsInEnum().WithMessage(ShiftMessages.InvalidDirection);
    }
}

public sealed class StartShiftRequestValidator : AbstractValidator<StartShiftRequest>
{
    public StartShiftRequestValidator()
    {
        RuleFor(r => r.DriverId).NotEmpty().WithMessage("Seleccione el chofer.");
        RuleFor(r => r.BusId).NotEmpty().WithMessage("Seleccione el bus.");
        RuleFor(r => r.Direction).IsInEnum().WithMessage(ShiftMessages.InvalidDirection);
    }
}

public sealed class ForceCloseShiftRequestValidator : AbstractValidator<ForceCloseShiftRequest>
{
    public ForceCloseShiftRequestValidator()
    {
        RuleFor(r => r.Note)
            .MaximumLength(Shift.CloseNoteMaxLength)
            .WithMessage($"La nota no puede tener más de {Shift.CloseNoteMaxLength} caracteres.");
    }
}

public sealed class ReportOccupancyRequestValidator : AbstractValidator<ReportOccupancyRequest>
{
    public ReportOccupancyRequestValidator()
    {
        RuleFor(r => r.Level).IsInEnum().WithMessage("El nivel de ocupación no es válido. Use Empty, Seats o Full.");
    }
}

internal static class ShiftMessages
{
    public const string InvalidDirection = "El sentido no es válido. Use Outbound (ida) o Inbound (vuelta).";
}
