using System.Globalization;
using System.Text;
using MiBus.Infrastructure.Tracking.Poc;

namespace MiBus.Api.Tracking;

/// <summary>
/// Endpoints de medición de la PoC del Hito 1. Se mapean solo en Development y no forman parte del
/// contrato OpenAPI (no se generan clientes para ellos).
/// </summary>
internal static class PocEndpoints
{
    public static IEndpointRouteBuilder MapPocEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/poc").ExcludeFromDescription();

        group.MapGet("/stats", (IPocStats stats) => TypedResults.Ok(stats.GetSnapshot()));

        group.MapGet("/positions.csv", (IPocStats stats) =>
            TypedResults.Text(ToCsv(stats.GetPositionLog()), "text/csv", Encoding.UTF8));

        return app;
    }

    private static string ToCsv(IReadOnlyList<PocPositionLogEntry> entries)
    {
        var csv = new StringBuilder();
        csv.AppendLine(
            "receivedAt,busId,transport,sessionId,seq,recordedAt,lat,lng,accuracyM,speedKmh,heading,outcome,broadcast,sanitizedFields,latencyMs");

        foreach (var entry in entries)
        {
            csv.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{entry.ReceivedAt:O},{entry.BusId},{entry.Transport},{entry.SessionId},{entry.Seq},{entry.RecordedAt:O}," +
                $"{entry.Lat},{entry.Lng},{entry.AccuracyM},{entry.SpeedKmh},{entry.Heading},{entry.Outcome}," +
                $"{(entry.Broadcast ? "true" : "false")},{entry.SanitizedFields},{(entry.ReceivedAt - entry.RecordedAt).TotalMilliseconds}"));
        }

        return csv.ToString();
    }
}
