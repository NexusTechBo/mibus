using System.Text.Json;
using MiBus.Domain.Common;

namespace MiBus.Domain.Auditing;

public sealed class AuditLog : ITenantScoped
{
    public const int ActionMaxLength = 100;
    public const int EntityMaxLength = 100;

    private AuditLog()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    public Guid? TenantId { get; private set; }

    public ActorType ActorType { get; private set; }

    public Guid? ActorId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string Entity { get; private set; } = string.Empty;

    public Guid? EntityId { get; private set; }

    public string? Data { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static AuditLog Record(
        ActorType actorType,
        Guid? actorId,
        string action,
        string entity,
        Guid? entityId,
        string? data,
        Guid? tenantId = null)
    {
        if (!Enum.IsDefined(actorType))
        {
            throw new ArgumentOutOfRangeException(nameof(actorType));
        }

        if ((actorType == ActorType.System) != (actorId is null) || actorId == Guid.Empty)
        {
            throw new ArgumentException("El actor no corresponde a su tipo.", nameof(actorId));
        }

        if (tenantId == Guid.Empty || entityId == Guid.Empty)
        {
            throw new ArgumentException("Los identificadores no pueden estar vacíos.");
        }

        return new AuditLog
        {
            TenantId = tenantId,
            ActorType = actorType,
            ActorId = actorId,
            Action = RequiredName(action, ActionMaxLength, nameof(action)),
            Entity = RequiredName(entity, EntityMaxLength, nameof(entity)),
            EntityId = entityId,
            Data = ValidJsonOrNull(data),
        };
    }

    private static string RequiredName(string? value, int maxLength, string parameterName) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength
            ? throw new ArgumentException($"Se requiere un valor de hasta {maxLength} caracteres.", parameterName)
            : value.Trim();

    private static string? ValidJsonOrNull(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            return null;
        }

        try
        {
            using var _ = JsonDocument.Parse(data);
        }
        catch (JsonException error)
        {
            throw new ArgumentException("Los datos de auditoría deben ser JSON válido.", nameof(data), error);
        }

        return data;
    }
}
