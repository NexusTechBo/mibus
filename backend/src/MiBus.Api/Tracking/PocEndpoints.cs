using System.Globalization;
using System.Net;
using System.Text;
using MiBus.Infrastructure.Tracking.Poc;

namespace MiBus.Api.Tracking;

/// <summary>
/// Endpoints de medición de la PoC del Hito 1. Se mapean solo en Development, no forman parte del
/// contrato OpenAPI y solo responden a peticiones locales directas (ver <see cref="IsLocalDirectRequest"/>).
/// </summary>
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

    /// <summary>
    /// Petición desde loopback y sin cabeceras de proxy. <c>cloudflared</c> se conecta desde loopback pero agrega
    /// <c>Cf-Connecting-Ip</c>/<c>X-Forwarded-For</c>, así que lo que llega por el túnel recibe 404.
    /// </summary>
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
