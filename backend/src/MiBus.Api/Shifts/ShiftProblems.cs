using MiBus.Application.Shifts;
using Microsoft.AspNetCore.Mvc;

namespace MiBus.Api.Shifts;

internal static class ShiftProblems
{
    public const string LicenseExpired = "license-expired";
    public const string DriverUnavailable = "driver-unavailable";
    public const string DriverInShift = "driver-in-shift";
    public const string BusUnavailable = "bus-unavailable";
    public const string BusInShift = "bus-in-shift";
    public const string NoPublishedRoute = "no-published-route";
    public const string ShiftClosed = "shift-closed";
    public const string LineHasActiveShifts = "line-has-active-shifts";

    public static ProblemDetails For(ShiftRuleException exception)
    {
        var (status, type, title) = exception.Rule switch
        {
            ShiftRule.LicenseExpired => (StatusCodes.Status422UnprocessableEntity, LicenseExpired, "Licencia vencida"),
            ShiftRule.DriverUnavailable => (StatusCodes.Status422UnprocessableEntity, DriverUnavailable, "Chofer no disponible"),
            ShiftRule.DriverInShift => (StatusCodes.Status409Conflict, DriverInShift, "El chofer ya está en turno"),
            ShiftRule.BusUnavailable => (StatusCodes.Status422UnprocessableEntity, BusUnavailable, "Bus no disponible"),
            ShiftRule.BusInShift => (StatusCodes.Status409Conflict, BusInShift, "El bus ya está en turno"),
            ShiftRule.NoPublishedRoute => (StatusCodes.Status422UnprocessableEntity, NoPublishedRoute, "Sin ruta publicada"),
            ShiftRule.ShiftClosed => (StatusCodes.Status409Conflict, ShiftClosed, "Turno terminado"),
            ShiftRule.LineHasActiveShifts => (StatusCodes.Status409Conflict, LineHasActiveShifts, "La línea tiene turnos activos"),
            _ => throw new ArgumentOutOfRangeException(nameof(exception), exception.Rule, null),
        };

        var problem = new ProblemDetails { Status = status, Type = type, Title = title, Detail = exception.Message };
        foreach (var (key, value) in exception.Details)
        {
            problem.Extensions[key] = value;
        }

        return problem;
    }
}
