using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.Domain.Alerts;

namespace MiBus.Application.Alerts;

[Description(
    "Alerta de operación de un bus. status es Open mientras la condición siga; closeReason dice si se resolvió (Resolved) o si terminó " +
    "el turno (ShiftEnded). startedAt es cuándo empezó la condición y openedAt cuándo el Worker la confirmó. Atender (acknowledgedAt) " +
    "no la cierra. lat y lng son la posición del bus al abrirla; landmarkName, el punto de referencia más cercano por avance sobre la ruta. " +
    "peakOffRouteM es la mayor distancia a la ruta (solo OffRoute).")]
public sealed record AlertResponse(
    Guid Id,
    AlertType Type,
    AlertStatus Status,
    Guid LineId,
    string LineCode,
    Guid BusId,
    string InternalNumber,
    string Plate,
    Guid ShiftId,
    Guid? TripId,
    Direction? Direction,
    ShiftDriverResponse Driver,
    DateTimeOffset StartedAt,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    AlertCloseReason? CloseReason,
    int? PeakOffRouteM,
    string? LandmarkName,
    double? Lat,
    double? Lng,
    DateTimeOffset? AcknowledgedAt,
    string? AcknowledgedByName,
    string? Note);

public sealed record AlertTypeCounts(int OffRoute, int Stopped, int NoSignal);

[Description("Alertas abiertas de la central (o de la línea pedida): total, sin atender y por tipo.")]
public sealed record AlertSummaryResponse(int Open, int OpenUnacknowledged, AlertTypeCounts ByType);

public sealed record AcknowledgeAlertRequest(
    [property: Description("Nota opcional de quien atiende (hasta 500 caracteres). Se guarda sin espacios al inicio ni al final.")] string? Note = null);

public sealed record AlertListQuery(
    AlertStatus? Status = null,
    AlertType? Type = null,
    Guid? LineId = null,
    Guid? BusId = null,
    bool? Acknowledged = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Q = null,
    string? FromText = null,
    string? ToText = null);

[Description(
    "Umbrales de alertas de la central. Sin configuración propia devuelve los valores por defecto con version 0. " +
    "Los cambios aplican desde la siguiente pasada del Worker (cada 30 s).")]
public sealed record AlertSettingsResponse(
    bool OffRouteEnabled,
    int OffRouteM,
    int OffRouteMinutes,
    bool StoppedEnabled,
    int StoppedMinutes,
    int TerminalRadiusM,
    bool NoSignalEnabled,
    int NoSignalMinutes,
    [property: Description(ConcurrencyToken.Description + " Es 0 mientras la central use los valores por defecto.")] uint Version);

public sealed record UpdateAlertSettingsRequest(
    bool OffRouteEnabled,
    [property: Description("Distancia a la ruta para considerar al bus fuera de ruta, 100 a 2000 m.")] int OffRouteM,
    [property: Description("Minutos seguidos fuera de ruta para abrir la alerta, 1 a 30.")] int OffRouteMinutes,
    bool StoppedEnabled,
    [property: Description("Minutos detenido en mitad del recorrido para abrir la alerta, 3 a 60.")] int StoppedMinutes,
    [property: Description("Radio en metros desde cada extremo de la ruta donde no se avisa que el bus está detenido, 100 a 1000.")] int TerminalRadiusM,
    bool NoSignalEnabled,
    [property: Description("Minutos sin recibir posiciones de un turno activo para abrir la alerta, 1 a 30.")] int NoSignalMinutes,
    [property: Description("La version que devolvió el GET (0 si la central aún usa los valores por defecto).")] uint Version)
{
    public AlertThresholds ToThresholds() => new(
        OffRouteEnabled,
        OffRouteM,
        OffRouteMinutes,
        StoppedEnabled,
        StoppedMinutes,
        TerminalRadiusM,
        NoSignalEnabled,
        NoSignalMinutes);
}

public sealed class AcknowledgeAlertRequestValidator : AbstractValidator<AcknowledgeAlertRequest>
{
    public AcknowledgeAlertRequestValidator()
    {
        RuleFor(r => r.Note)
            .Must(note => note is null || note.Trim().Length <= Alert.NoteMaxLength)
            .WithMessage($"La nota no puede tener más de {Alert.NoteMaxLength} caracteres.");
    }
}

public sealed class UpdateAlertSettingsRequestValidator : AbstractValidator<UpdateAlertSettingsRequest>
{
    public UpdateAlertSettingsRequestValidator()
    {
        RuleFor(r => r.OffRouteM)
            .InclusiveBetween(AlertThresholds.MinOffRouteM, AlertThresholds.MaxOffRouteM)
            .WithMessage($"La distancia fuera de ruta debe estar entre {AlertThresholds.MinOffRouteM} y {AlertThresholds.MaxOffRouteM} m.");
        RuleFor(r => r.OffRouteMinutes)
            .InclusiveBetween(AlertThresholds.MinOffRouteMinutes, AlertThresholds.MaxOffRouteMinutes)
            .WithMessage($"El tiempo fuera de ruta debe estar entre {AlertThresholds.MinOffRouteMinutes} y {AlertThresholds.MaxOffRouteMinutes} min.");
        RuleFor(r => r.StoppedMinutes)
            .InclusiveBetween(AlertThresholds.MinStoppedMinutes, AlertThresholds.MaxStoppedMinutes)
            .WithMessage($"El tiempo detenido debe estar entre {AlertThresholds.MinStoppedMinutes} y {AlertThresholds.MaxStoppedMinutes} min.");
        RuleFor(r => r.TerminalRadiusM)
            .InclusiveBetween(AlertThresholds.MinTerminalRadiusM, AlertThresholds.MaxTerminalRadiusM)
            .WithMessage($"El radio de los extremos debe estar entre {AlertThresholds.MinTerminalRadiusM} y {AlertThresholds.MaxTerminalRadiusM} m.");
        RuleFor(r => r.NoSignalMinutes)
            .InclusiveBetween(AlertThresholds.MinNoSignalMinutes, AlertThresholds.MaxNoSignalMinutes)
            .WithMessage($"El tiempo sin señal debe estar entre {AlertThresholds.MinNoSignalMinutes} y {AlertThresholds.MaxNoSignalMinutes} min.");
    }
}

public sealed class AlertListQueryValidator : AbstractValidator<AlertListQuery>
{
    public const string MissingOffsetMessage =
        "La fecha debe incluir la zona horaria (por ejemplo 2026-12-15T08:00:00-04:00 o 2026-12-15T12:00:00Z).";

    public AlertListQueryValidator()
    {
        RuleFor(q => q.FromText).Must(OffsetDateText.IsMissingOrHasOffset).OverridePropertyName("from").WithMessage(MissingOffsetMessage);
        RuleFor(q => q.ToText).Must(OffsetDateText.IsMissingOrHasOffset).OverridePropertyName("to").WithMessage(MissingOffsetMessage);
        RuleFor(q => q.To)
            .Must((query, to) => query.From is not { } from || to is not { } until || from <= until)
            .OverridePropertyName("to")
            .WithMessage("La fecha final debe ser posterior a la inicial.");
        RuleFor(q => q.LineId).NotEqual(Guid.Empty).WithMessage("La línea no es válida.");
        RuleFor(q => q.BusId).NotEqual(Guid.Empty).WithMessage("El bus no es válido.");
        RuleFor(q => q.Q)
            .MaximumLength(RequestErrors.MaxSearchLength)
            .WithMessage($"La búsqueda no puede tener más de {RequestErrors.MaxSearchLength} caracteres.");
    }
}
