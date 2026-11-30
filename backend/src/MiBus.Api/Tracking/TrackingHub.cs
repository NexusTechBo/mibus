using System.Text.Json;
using MiBus.Api.Auth;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Tracking;

/// <summary>Métodos que el servidor invoca en los clientes de <see cref="TrackingHub"/>.</summary>
public interface ITrackingClient
{
    /// <summary>
    /// Un bus de la línea y sentido que el cliente mira se movió. Los eventos pueden llegar fuera de orden
    /// (por ejemplo, entre la foto de <c>JoinLine</c> y un evento simultáneo): el receptor descarta los que
    /// tengan <c>recordedAt</c> menor o igual al último que ya tiene de ese bus.
    /// </summary>
    /// <param name="busMoved">Última posición del bus.</param>
    /// <returns>Tarea de envío.</returns>
    Task BusMoved(BusMoved busMoved);
}

/// <summary>
/// Hub de ubicación en tiempo real (<c>/hubs/tracking</c>). Los receptores (pasajero, panel) son anónimos
/// y se suscriben por línea y sentido; el chofer envía lotes con <see cref="SendPositions"/>.
/// </summary>
/// <remarks>
/// <para>Los grupos de SignalR pertenecen a la conexión: al reconectar (nueva conexión) el cliente ya no está en
/// ningún grupo y debe volver a llamar <see cref="JoinLine"/>.</para>
/// <para>Errores: un <see cref="HubException"/> cuyo mensaje empieza con <see cref="InvalidBatchPrefix"/> indica
/// datos inválidos que no se deben reenviar tal cual; cualquier otro error es del servidor y se reintenta.</para>
/// </remarks>
public sealed class TrackingHub(
    ILiveBusStore liveBusStore,
    IPositionIngestionService ingestion,
    IOptions<JsonHubProtocolOptions> protocolOptions) : Hub<ITrackingClient>
{
    /// <summary>Ruta del hub.</summary>
    public const string Path = "/hubs/tracking";

    /// <summary>Tamaño máximo de un mensaje entrante (un lote de 500 posiciones ocupa ~90 KB).</summary>
    public const long MaximumReceiveMessageSize = 256 * 1024;

    /// <summary>Prefijo de los mensajes de error por datos inválidos.</summary>
    public const string InvalidBatchPrefix = "invalid-batch: ";

    /// <summary>Se suscribe a los <c>BusMoved</c> de una línea y sentido y devuelve la foto actual.</summary>
    /// <param name="lineId">Línea.</param>
    /// <param name="direction">Sentido.</param>
    /// <returns>Última posición de cada bus de la línea y sentido.</returns>
    public async Task<IReadOnlyList<BusMoved>> JoinLine(Guid lineId, Direction direction)
    {
        EnsureDefined(direction);

        // Primero el grupo y después la foto: así no se pierde un evento que llegue entre ambos.
        await Groups.AddToGroupAsync(Context.ConnectionId, TrackingGroups.Line(lineId, direction), Context.ConnectionAborted);
        return await liveBusStore.GetLineSnapshotAsync(lineId, direction, Context.ConnectionAborted);
    }

    /// <summary>Deja de recibir los <c>BusMoved</c> de una línea y sentido.</summary>
    /// <param name="lineId">Línea.</param>
    /// <param name="direction">Sentido.</param>
    /// <returns>Tarea.</returns>
    public Task LeaveLine(Guid lineId, Direction direction)
    {
        EnsureDefined(direction);
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, TrackingGroups.Line(lineId, direction), Context.ConnectionAborted);
    }

    /// <summary>Recibe un lote de posiciones del chofer autenticado (transporte A de la PoC).</summary>
    /// <param name="batch">
    /// Lote de 1 a 500 posiciones (contrato <see cref="PositionBatch"/>). Llega como JSON crudo y se
    /// deserializa aquí para que un campo obligatorio ausente sea un error <see cref="InvalidBatchPrefix"/>
    /// y no un error genérico de SignalR al enlazar argumentos.
    /// </param>
    /// <returns>Confirmación del lote.</returns>
    /// <exception cref="HubException">Si el lote es inválido (mensaje con <see cref="InvalidBatchPrefix"/>).</exception>
    /// <exception cref="InvalidOperationException">Si la identidad autenticada está incompleta (error del servidor).</exception>
    [Authorize(Policy = DriverClaims.DriverPolicy)]
    public async Task<PositionBatchResult> SendPositions(JsonElement batch)
    {
        if (!Context.User.TryGetPositionSender(out var sender))
        {
            throw new InvalidOperationException("El usuario autenticado no tiene los claims de chofer esperados.");
        }

        var outcome = await ingestion.IngestAsync(sender, Deserialize(batch), PositionTransport.Hub, Context.ConnectionAborted);
        if (!outcome.IsValid)
        {
            var details = string.Join(" ", outcome.Errors.SelectMany(error => error.Value));
            throw new HubException($"{InvalidBatchPrefix}El lote de posiciones no es válido. {details}");
        }

        return outcome.Result;
    }

    private PositionBatch Deserialize(JsonElement batch)
    {
        try
        {
            return batch.Deserialize<PositionBatch>(protocolOptions.Value.PayloadSerializerOptions)
                ?? throw new HubException($"{InvalidBatchPrefix}El lote de posiciones es obligatorio.");
        }
        catch (JsonException exception)
        {
            throw new HubException(
                $"{InvalidBatchPrefix}El lote no tiene el formato esperado en '{exception.Path ?? "$"}': " +
                "faltan campos obligatorios o algún valor tiene un tipo inválido.");
        }
    }

    private static void EnsureDefined(Direction direction)
    {
        if (!Enum.IsDefined(direction))
        {
            throw new HubException($"{InvalidBatchPrefix}El sentido no es válido. Use \"Outbound\" o \"Inbound\".");
        }
    }
}
