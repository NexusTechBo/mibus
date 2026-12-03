using System.Globalization;
using System.Net;
using System.Text;
using MiBus.Infrastructure.Tracking.Poc;

namespace MiBus.Api.Tracking;

internal static class PocEndpoints
{
    private static readonly string[] ProxyHeaders = ["Cf-Connecting-Ip", "X-Forwarded-For", "Forwarded"];

    public static IEndpointRouteBuilder MapPocEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/poc")
            .ExcludeFromDescription()
            .AddEndpointFilter(async (context, next) =>
                IsLocalDirectRequest(context.HttpContext) ? await next(context) : TypedResults.NotFound());

        group.MapGet("/stats", (IPocStats stats) => TypedResults.Ok(stats.GetSnapshot()));

        group.MapGet("/positions.csv", (IPocStats stats) =>
            TypedResults.Text(ToCsv(stats.GetPositionLog()), "text/csv", Encoding.UTF8));

        return app;
    }

    internal static bool IsLocalDirectRequest(HttpContext context)
    {
        if (ProxyHeaders.Any(header => context.Request.Headers.ContainsKey(header)))
        {
            return false;
        }

        var remote = context.Connection.RemoteIpAddress;
        if (remote is null)
        {
            return false;
        }

        return IPAddress.IsLoopback(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote);
    }

    private static string ToCsv(IReadOnlyList<PocPositionLogEntry> entries)
    {
        var csv = new StringBuilder();
        csv.AppendLine(
            "receivedAt,busId,shiftId,direction,transport,sessionId,seq,recordedAt,lat,lng,accuracyM,speedKmh,heading,outcome,broadcast," +
            "sanitizedFields,latencyMs");

        foreach (var entry in entries)
        {
            csv.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{entry.ReceivedAt:O},{entry.BusId},{entry.ShiftId},{entry.Direction},{entry.Transport},{entry.SessionId},{entry.Seq}," +
                $"{entry.RecordedAt:O}," +
                $"{entry.Lat},{entry.Lng},{entry.AccuracyM},{entry.SpeedKmh},{entry.Heading},{entry.Outcome}," +
                $"{(entry.Broadcast ? "true" : "false")},{entry.SanitizedFields},{(entry.ReceivedAt - entry.RecordedAt).TotalMilliseconds}"));
        }

        return csv.ToString();
    }
}
