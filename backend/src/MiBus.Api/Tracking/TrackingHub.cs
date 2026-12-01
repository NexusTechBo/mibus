using System.Text.Json;
using MiBus.Api.Auth;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Tracking;

public interface ITrackingClient
{
    Task BusMoved(BusMoved busMoved);
}

public sealed class TrackingHub(
    ILiveBusStore liveBusStore,
    IPositionIngestionService ingestion,
    IOptions<JsonHubProtocolOptions> protocolOptions) : Hub<ITrackingClient>
{
    public const string Path = "/hubs/tracking";

    public const long MaximumReceiveMessageSize = 256 * 1024;

    public const string InvalidBatchPrefix = "invalid-batch: ";

    public async Task<IReadOnlyList<BusMoved>> JoinLine(Guid lineId, Direction direction)
    {
        EnsureDefined(direction);

        await Groups.AddToGroupAsync(Context.ConnectionId, TrackingGroups.Line(lineId, direction), Context.ConnectionAborted);
        return await liveBusStore.GetLineSnapshotAsync(lineId, direction, Context.ConnectionAborted);
    }

    public Task LeaveLine(Guid lineId, Direction direction)
    {
        EnsureDefined(direction);
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, TrackingGroups.Line(lineId, direction), Context.ConnectionAborted);
    }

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
