using MiBus.Domain;

namespace MiBus.Application.Shifts;

public enum ShiftRule
{
    LicenseExpired,

    DriverUnavailable,

    DriverInShift,

    BusUnavailable,

    BusInShift,

    NoPublishedRoute,

    ShiftClosed,

    LineHasActiveShifts,
}

public sealed class ShiftRuleException(ShiftRule rule, string message, IReadOnlyDictionary<string, object?>? details = null)
    : Exception(message)
{
    public ShiftRule Rule { get; } = rule;

    public IReadOnlyDictionary<string, object?> Details { get; } = details ?? new Dictionary<string, object?>();

    public static ShiftRuleException LicenseExpired(DateOnly expiredOn) => new(
        ShiftRule.LicenseExpired,
        $"La licencia de conducir venció el {expiredOn:dd/MM/yyyy}. Renuévela y pida a la central que actualice la fecha.",
        new Dictionary<string, object?> { ["licenseExpiresOn"] = expiredOn });

    public static ShiftRuleException DriverSuspended() =>
        new(ShiftRule.DriverUnavailable, "El chofer está suspendido y no puede iniciar turnos.");

    public static ShiftRuleException DriverInShift(Guid shiftId) => new(
        ShiftRule.DriverInShift,
        "El chofer ya tiene un turno activo. Termínelo antes de iniciar otro.",
        new Dictionary<string, object?> { ["shiftId"] = shiftId });

    public static ShiftRuleException BusUnavailable(string message) => new(ShiftRule.BusUnavailable, message);

    public static ShiftRuleException BusInShift(Guid shiftId, string internalNumber, string driverName) => new(
        ShiftRule.BusInShift,
        $"El bus {internalNumber} está en turno con {driverName}.",
        new Dictionary<string, object?>
        {
            ["shiftId"] = shiftId,
            ["internalNumber"] = internalNumber,
            ["driverName"] = driverName,
        });

    public static ShiftRuleException NoPublishedRoute(Direction direction) => new(
        ShiftRule.NoPublishedRoute,
        $"La línea no tiene una ruta publicada de {(direction == Direction.Outbound ? "ida" : "vuelta")}. Pida a la central que la publique.");

    public static ShiftRuleException ShiftClosed() => new(ShiftRule.ShiftClosed, "El turno ya terminó.");

    public static ShiftRuleException LineHasActiveShifts(int activeShifts) => new(
        ShiftRule.LineHasActiveShifts,
        $"La línea tiene {activeShifts} turno(s) activo(s). Ciérrelos antes de desactivarla.",
        new Dictionary<string, object?> { ["activeShifts"] = activeShifts });
}
