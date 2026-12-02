using System.Text.Json;
using MiBus.Application.Platform;
using MiBus.Domain.Auditing;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;

namespace MiBus.Application.Identity.Login;

public sealed class AuthAudit(IPlatformDbContext db)
{
    public const string UserEntity = "user";
    public const string DriverEntity = "driver";
    public const string RefreshTokenFamilyEntity = "refresh_token_family";

    public void ByUser(User user, string action, object? data = null) =>
        db.AuditLogs.Add(AuditLog.Record(ActorType.User, user.Id, action, UserEntity, user.Id, Serialize(data), user.TenantId));

    public void ByDriver(Driver driver, string action, object? data = null) =>
        db.AuditLogs.Add(AuditLog.Record(ActorType.Driver, driver.Id, action, DriverEntity, driver.Id, Serialize(data), driver.TenantId));

    public void BySystem(string action, string entity, Guid entityId, Guid? tenantId, object? data = null) =>
        db.AuditLogs.Add(AuditLog.Record(ActorType.System, null, action, entity, entityId, Serialize(data), tenantId));

    private static string? Serialize(object? data) => data is null ? null : JsonSerializer.Serialize(data);
}

public static class AuthAuditActions
{
    public const string UserLockedOut = "user.locked_out";
    public const string UserPasswordInitialSet = "user.password_initial_set";
    public const string UserPasswordChanged = "user.password_changed";
    public const string UserMfaEnrolled = "user.mfa_enrolled";
    public const string UserRecoveryCodeUsed = "user.recovery_code_used";
    public const string UserRecoveryCodesRegenerated = "user.recovery_codes_regenerated";
    public const string DriverLockedOut = "driver.locked_out";
    public const string DriverDeviceBound = "driver.device_bound";
    public const string RefreshTokenReplayDetected = "refresh_token.replay_detected";
}
