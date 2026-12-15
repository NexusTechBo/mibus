using System.Text.Json;
using MiBus.Api.Auth;
using MiBus.Application.Public;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Tracking;

public interface ITrackingClient
{
    Task BusMoved(BusMoved busMoved);

    Task LineBusMoved(LineBusMoved lineBusMoved);

    Task BusRemoved(BusRemoved busRemoved);
}

public sealed class TrackingHub(
    ILiveBusStore liveBusStore,
    IPositionIngestionService ingestion,
    IPublicLineDirectory publicLines,
    TenantLineSnapshot tenantLines,
    LiveBusOptions liveOptions,
    EtaOptions etaOptions,
    TimeProvider timeProvider,
    IOptions<JsonHubProtocolOptions> protocolOptions) : Hub<ITrackingClient>
{
    public const string Path = "/hubs/tracking";

    public const long MaximumReceiveMessageSize = 256 * 1024;

    public const int MaxLineGroupsPerConnection = 4;

    public const int MaxFailedJoinAttempts = 20;

    public const string TooManyAttemptsPrefix = "too-many-attempts: ";

    public const string InvalidBatchPrefix = "invalid-batch: ";

    public const string NoActiveShiftPrefix = "no-active-shift: ";

    public const string LineNotFoundPrefix = "line-not-found: ";

    public const string TooManyLinesPrefix = "too-many-lines: ";

    private const string LineGroupsKey = "mibus.lineGroups";

    private const string FailedJoinsKey = "mibus.failedJoins";

    private const string TenantGroupKey = "mibus.tenantGroup";

    private const string TenantLineGroupsKey = "mibus.tenantLineGroups";

    public async Task<IReadOnlyList<BusMoved>> JoinLine(Guid lineId, Direction direction)
    {
        EnsureDefined(direction);
        var group = TrackingGroups.Line(lineId, direction);
        var joined = LineGroups();
        if (!joined.Contains(group) && joined.Count >= MaxLineGroupsPerConnection)
        {
            throw new HubException(
                $"{TooManyLinesPrefix}Puede seguir como máximo {MaxLineGroupsPerConnection} líneas a la vez. Deje de seguir alguna e intente de nuevo.");
        }

        var failedJoins = Context.Items.TryGetValue(FailedJoinsKey, out var value) && value is int count ? count : 0;
        if (failedJoins >= MaxFailedJoinAttempts)
        {
            Context.Abort();
            throw new HubException($"{TooManyAttemptsPrefix}Demasiados intentos con líneas que no existen. Vuelva a conectarse más tarde.");
        }

        if (!await publicLines.IsPublicAsync(lineId, Context.ConnectionAborted))
        {
            Context.Items[FailedJoinsKey] = failedJoins + 1;
            throw new HubException($"{LineNotFoundPrefix}La línea no existe o no está disponible.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
        joined.Add(group);
        return Snapshot(await liveBusStore.GetLineAsync(lineId, direction, Context.ConnectionAborted));
    }

    public Task LeaveLine(Guid lineId, Direction direction)
    {
        EnsureDefined(direction);
        var group = TrackingGroups.Line(lineId, direction);
        LineGroups().Remove(group);
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
    }

    [Authorize(Policy = AuthPolicies.TenantStaff)]
    public async Task<IReadOnlyList<BusMoved>> JoinTenant()
    {
        var tenantId = TenantOfCaller();
        await LeaveTenantLineGroupsAsync();
        await Groups.AddToGroupAsync(Context.ConnectionId, TrackingGroups.Tenant(tenantId), Context.ConnectionAborted);
        Context.Items[TenantGroupKey] = true;
        return Snapshot(await liveBusStore.GetTenantAsync(tenantId, Context.ConnectionAborted));
    }

    [Authorize(Policy = AuthPolicies.TenantStaff)]
    public async Task LeaveTenant()
    {
        Context.Items.Remove(TenantGroupKey);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TrackingGroups.Tenant(TenantOfCaller()), Context.ConnectionAborted);
    }

    [Authorize(Policy = AuthPolicies.TenantStaff)]
    public async Task<IReadOnlyList<BusMoved>> JoinTenantLine(Guid lineId)
    {
        var tenantId = TenantOfCaller();
        if (!await tenantLines.BelongsToTenantAsync(tenantId, lineId, Context.ConnectionAborted))
        {
            throw new HubException($"{LineNotFoundPrefix}La línea no existe o no es de su central.");
        }

        if (Context.Items.Remove(TenantGroupKey))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, TrackingGroups.Tenant(tenantId), Context.ConnectionAborted);
        }

        var group = TrackingGroups.TenantLine(tenantId, lineId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
        TenantLineGroups().Add(group);
        return Snapshot(await tenantLines.ReadAsync(tenantId, lineId, Context.ConnectionAborted));
    }

    [Authorize(Policy = AuthPolicies.TenantStaff)]
    public Task LeaveTenantLine(Guid lineId)
    {
        var group = TrackingGroups.TenantLine(TenantOfCaller(), lineId);
        TenantLineGroups().Remove(group);
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
    }

    [Authorize(Policy = DriverClaims.DriverPolicy)]
    public async Task<PositionBatchResult> SendPositions(JsonElement batch)
    {
        if (!Context.User.TryGetDriverIdentity(out var driver))
        {
            throw new InvalidOperationException("El usuario autenticado no tiene los claims de chofer esperados.");
        }

        var outcome = await ingestion.IngestAsync(driver, Deserialize(batch), PositionTransport.Hub, Context.ConnectionAborted);
        if (outcome.NoActiveShift)
        {
            throw new HubException(
                $"{NoActiveShiftPrefix}No tiene un turno activo. Inicie un turno para compartir su ubicación; " +
                "las posiciones de este lote se descartan.");
        }

        if (!outcome.IsValid)
        {
            var details = string.Join(" ", outcome.Errors.SelectMany(error => error.Value));
            throw new HubException($"{InvalidBatchPrefix}El lote de posiciones no es válido. {details}");
        }

        return outcome.Result;
    }

    private IReadOnlyList<BusMoved> Snapshot(LiveRead<IReadOnlyList<LiveBusState>> read)
    {
        if (!read.IsAvailable)
        {
            return [];
        }

        var now = timeProvider.GetUtcNow();
        return [.. read.Value.Select(state => LiveBusMessages.ToBusMoved(state, now, liveOptions.OccupancyStaleAfter, etaOptions.MaxOffRouteM))];
    }

    private HashSet<string> LineGroups() => GroupSet(LineGroupsKey);

    private HashSet<string> TenantLineGroups() => GroupSet(TenantLineGroupsKey);

    private HashSet<string> GroupSet(string key)
    {
        if (Context.Items.TryGetValue(key, out var value) && value is HashSet<string> groups)
        {
            return groups;
        }

        var created = new HashSet<string>(StringComparer.Ordinal);
        Context.Items[key] = created;
        return created;
    }

    private async Task LeaveTenantLineGroupsAsync()
    {
        var groups = TenantLineGroups();
        foreach (var group in groups)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
        }

        groups.Clear();
    }

    private Guid TenantOfCaller() =>
        Context.User is { } user && DriverClaims.TryGetSingleGuid(user, AuthClaimTypes.TenantId, out var tenantId)
            ? tenantId
            : throw new HubException("El usuario autenticado no pertenece a una central.");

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
