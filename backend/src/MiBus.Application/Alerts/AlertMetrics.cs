using System.Diagnostics.Metrics;

namespace MiBus.Application.Alerts;

public static class AlertMetrics
{
    public const string MeterName = "MiBus.Alerts";

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> Opened =
        Meter.CreateCounter<long>("mibus.alerts.opened", description: "Alertas abiertas por el Worker.");

    public static readonly Counter<long> Closed =
        Meter.CreateCounter<long>("mibus.alerts.closed", description: "Alertas cerradas por el Worker (resueltas o por fin de turno).");

    public static readonly Counter<long> Skipped =
        Meter.CreateCounter<long>("mibus.alerts.skipped", description: "Pasadas por central sin evaluar condiciones porque Redis no respondió o el historial está atrasado.");

    public static readonly Histogram<double> PassDuration =
        Meter.CreateHistogram<double>("mibus.alerts.pass.duration", unit: "ms", description: "Duración de cada pasada de detección (todas las centrales).");
}
