using System.Security.Claims;
using MiBus.Api.Auth;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Tracking;

/// <summary>Endpoints HTTP del chofer para posiciones (transporte C de la PoC).</summary>
internal static class DriverPositionEndpoints
{
    public static IEndpointRouteBuilder MapDriverPositionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/driver/positions", SendPositionsAsync)
            .RequireAuthorization(DriverClaims.DriverPolicy)
            .WithName("SendDriverPositions")
            .WithTags("Driver")
            .WithSummary("Enviar un lote de posiciones del chofer")
            .WithDescription(
                "Recibe de 1 a 500 posiciones ordenadas por seq. El bus, la línea y el sentido salen del token, " +
                "nunca del cuerpo. Las duplicadas por (sessionId, seq) y las rechazadas (recordedAt más de 1 min en " +
                "el futuro, coordenadas fuera de rango o accuracyM > 50) se cuentan en la confirmación para que el " +
                "chofer las borre de su cola: debe borrar todas las de seq <= lastSeq.")
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<Results<Ok<PositionBatchResult>, ValidationProblem>> SendPositionsAsync(
        PositionBatch batch,
        ClaimsPrincipal user,
        IPositionIngestionService ingestion,
        CancellationToken cancellationToken)
    {
        // La política Driver garantiza los claims; si faltan es un error de configuración del servidor.
        if (!user.TryGetPositionSender(out var sender))
        {
            throw new InvalidOperationException("El usuario autenticado no tiene los claims de chofer esperados.");
        }

        var outcome = await ingestion.IngestAsync(sender, batch, PositionTransport.Http, cancellationToken);
        if (!outcome.IsValid)
        {
            return TypedResults.ValidationProblem(
                outcome.Errors,
                title: "El lote de posiciones no es válido.");
        }

        return TypedResults.Ok(outcome.Result);
    }
}
