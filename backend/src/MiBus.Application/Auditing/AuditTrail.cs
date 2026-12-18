using System.Text.Json;
using MiBus.Domain.Auditing;

namespace MiBus.Application.Auditing;

public static class AuditTrail
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static AuditLog BySystem(string action, string entity, Guid entityId, object? data = null, Guid? tenantId = null) =>
        AuditLog.Record(ActorType.System, null, action, entity, entityId, data is null ? null : JsonSerializer.Serialize(data, Json), tenantId);

    public static AuditLog ByDriver(Guid driverId, string action, string entity, Guid entityId, object? data = null) =>
        AuditLog.Record(ActorType.Driver, driverId, action, entity, entityId, data is null ? null : JsonSerializer.Serialize(data, Json));

    public static AuditLog ByUser(Guid actorId, string action, string entity, Guid entityId, object? data = null, Guid? tenantId = null) =>
        AuditLog.Record(ActorType.User, actorId, action, entity, entityId, data is null ? null : JsonSerializer.Serialize(data, Json), tenantId);
}

public static class AuditEntities
{
    public const string Tenant = "tenant";
    public const string User = "user";
    public const string Driver = "driver";
    public const string Bus = "bus";
    public const string Route = "route";
    public const string Zone = "zone";
    public const string FareTable = "fare_table";
    public const string Shift = "shift";
    public const string Alert = "alert";
    public const string AlertSettings = "alert_settings";
}

public static class AuditActions
{
    public const string TenantCreated = "tenant.created";
    public const string TenantUpdated = "tenant.updated";
    public const string TenantSuspended = "tenant.suspended";
    public const string TenantReactivated = "tenant.reactivated";

    public const string UserCreated = "user.created";
    public const string UserUpdated = "user.updated";
    public const string UserRoleChanged = "user.role_changed";
    public const string UserDisabled = "user.disabled";
    public const string UserEnabled = "user.enabled";
    public const string UserAccessReset = "user.access_reset";

    public const string DriverCreated = "driver.created";
    public const string DriverUpdated = "driver.updated";
    public const string DriverSuspended = "driver.suspended";
    public const string DriverReactivated = "driver.reactivated";
    public const string DriverPinReset = "driver.pin_reset";
    public const string DriverDeviceUnlinked = "driver.device_unlinked";

    public const string BusCreated = "bus.created";
    public const string BusUpdated = "bus.updated";
    public const string BusRetired = "bus.retired";

    public const string RoutePublished = "route.published";
    public const string RouteArchived = "route.archived";

    public const string ZoneCreated = "zone.created";
    public const string ZoneUpdated = "zone.updated";
    public const string ZoneArchived = "zone.archived";

    public const string FareTablePublished = "fare_table.published";
    public const string FareTableArchived = "fare_table.archived";

    public const string ShiftCreatedByCentral = "shift.created_by_central";
    public const string ShiftForceClosed = "shift.force_closed";
    public const string ShiftTakenOver = "shift.taken_over";
    public const string ShiftAutoClosed = "shift.auto_closed";

    public const string AlertAcknowledged = "alert.acknowledged";
    public const string AlertSettingsUpdated = "alert_settings.updated";
}
