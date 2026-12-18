using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Alerts;
using MiBus.Application.Common;
using MiBus.Domain;

namespace MiBus.Application.Reports;

public sealed record OperationsReportQuery(DateOnly From, DateOnly To, Guid? LineId = null);

[Description("Tiempo promedio de las vueltas completas por sentido, en minutos. null si no hubo vueltas completas en ese sentido.")]
public sealed record TripMinutesByDirection(double? Outbound, double? Inbound);

[Description(
    "Totales del periodo. Una vuelta es completa si cubrió dentro de la ruta al menos el 80 % del recorrido; las incompletas también " +
    "cuentan. unmeasuredTrips son las vueltas en curso o que el Worker todavía no midió (unos 35 min después de cerrarse); las " +
    "medidas antes de calcular la completitud no son completas, incompletas ni sin medir, pero suman minutos y distancia. " +
    "serviceMinutes suma la duración de las vueltas (hasta ahora si siguen abiertas). medianHeadwayMinutes es la mediana de las " +
    "separaciones entre buses al pasar por el punto medio de la ruta, a cualquier hora.")]
public sealed record OperationsTotalsResponse(
    int CompletedTrips,
    int IncompleteTrips,
    int UnmeasuredTrips,
    int ServiceMinutes,
    double DistanceKm,
    int Shifts,
    int Buses,
    int Drivers,
    TripMinutesByDirection AvgTripMinutes,
    double? MedianHeadwayMinutes,
    AlertTypeCounts Alerts);

[Description("Un día calendario de La Paz. Cada vuelta cuenta en el día en que empezó; cada alerta, en el día en que se abrió.")]
public sealed record OperationsDayResponse(
    DateOnly Date,
    int CompletedTrips,
    int IncompleteTrips,
    int ServiceMinutes,
    double DistanceKm,
    int Alerts);

[Description("Franja horaria de La Paz para la frecuencia: desde fromLocal (incluida) hasta toLocal (excluida), en formato HH:mm.")]
public sealed record HeadwayBandResponse(string Key, string Label, string FromLocal, string ToLocal);

[Description(
    "Frecuencia de una línea y sentido en una franja: mediana en minutos de las separaciones entre pasos consecutivos por el punto " +
    "medio de la ruta, dentro del mismo día de La Paz y descartando las mayores a 60 min. samples es la cantidad de separaciones.")]
public sealed record HeadwayResponse(
    Guid LineId,
    string LineCode,
    Direction Direction,
    HeadwayBandResponse Band,
    double MedianMinutes,
    int Samples);

[Description("Operación de un bus en el periodo. lineCode es la línea actual del bus; drivers, los choferes que lo manejaron.")]
public sealed record BusOperationsResponse(
    Guid BusId,
    string InternalNumber,
    string Plate,
    string LineCode,
    IReadOnlyList<string> Drivers,
    int CompletedTrips,
    int IncompleteTrips,
    int ServiceMinutes,
    double DistanceKm,
    int Alerts);

[Description("Operación de un chofer en el periodo. buses son los internos que manejó; shifts, sus turnos con vueltas en el periodo.")]
public sealed record DriverOperationsResponse(
    Guid DriverId,
    string FullName,
    IReadOnlyList<string> Buses,
    int Shifts,
    int CompletedTrips,
    int IncompleteTrips,
    int ServiceMinutes,
    double DistanceKm,
    int Alerts);

[Description(
    "Reporte de operación de la central (o de la línea pedida) entre from y to, fechas de La Paz incluidas. Se calcula al momento " +
    "con las vueltas, turnos y alertas; las vueltas se miden unos 35 min después de cerrarse.")]
public sealed record OperationsReportResponse(
    DateOnly From,
    DateOnly To,
    Guid? LineId,
    string? LineCode,
    DateTimeOffset GeneratedAt,
    OperationsTotalsResponse Totals,
    IReadOnlyList<OperationsDayResponse> Days,
    IReadOnlyList<HeadwayResponse> Headways,
    IReadOnlyList<BusOperationsResponse> Buses,
    IReadOnlyList<DriverOperationsResponse> Drivers);

[Description("Vueltas de hoy de un bus. pendingTrips son las que siguen en curso o todavía no se midieron.")]
public sealed record BusTripsTodayResponse(Guid BusId, int CompletedTrips, int IncompleteTrips, int PendingTrips);

[Description(
    "Vueltas de hoy (día de La Paz) de la central o de la línea pedida. Una vuelta se mide unos 35 min después de cerrarse: hasta " +
    "entonces cuenta como pendiente.")]
public sealed record TodayReportResponse(
    DateOnly Date,
    int CompletedTrips,
    int IncompleteTrips,
    int PendingTrips,
    IReadOnlyList<BusTripsTodayResponse> ByBus);

public sealed record ReportFile(byte[] Content, string FileName)
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}

public sealed class OperationsReportQueryValidator : AbstractValidator<OperationsReportQuery>
{
    public const int MaxDays = 92;

    public OperationsReportQueryValidator(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        RuleFor(q => q.LineId).NotEqual(Guid.Empty).WithMessage("La línea no es válida.");
        RuleFor(q => q.To)
            .GreaterThanOrEqualTo(q => q.From)
            .WithMessage("La fecha final no puede ser anterior a la inicial.");
        RuleFor(q => q.To)
            .Must(to => to <= BoliviaTime.Today(timeProvider))
            .WithMessage("La fecha final no puede ser posterior a hoy.");
        RuleFor(q => q.To)
            .Must((query, to) => to < query.From || DaysIn(query.From, to) <= MaxDays)
            .WithMessage($"El periodo no puede tener más de {MaxDays} días.");
    }

    public static int DaysIn(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber + 1;
}
