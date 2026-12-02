using MiBus.Domain.Common;
using MiBus.Domain.Fleet;

namespace MiBus.Domain.Identity;

public sealed class RefreshToken
{
    public const int TokenHashLength = 32;

    private RefreshToken()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    public Guid FamilyId { get; private set; }

    public TokenSubjectType SubjectType { get; private set; }

    public Guid SubjectId { get; private set; }

    public Guid? TenantId { get; private set; }

    public byte[] TokenHash { get; private set; } = [];

    public string? DeviceId { get; private set; }

    public string SecurityStamp { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset AbsoluteExpiresAt { get; private set; }

    public Guid? ReplacedById { get; private set; }

    public DateTimeOffset? RotatedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static RefreshToken StartFamily(
        TokenSubjectType subjectType,
        Guid subjectId,
        Guid? tenantId,
        string? deviceId,
        string securityStamp,
        byte[] tokenHash,
        DateTimeOffset now,
        TimeSpan slidingLifetime,
        TimeSpan absoluteLifetime)
    {
        if (!Enum.IsDefined(subjectType))
        {
            throw new ArgumentOutOfRangeException(nameof(subjectType));
        }

        if (subjectId == Guid.Empty || tenantId == Guid.Empty)
        {
            throw new ArgumentException("Los identificadores no pueden estar vacíos.");
        }

        if (slidingLifetime <= TimeSpan.Zero || absoluteLifetime < slidingLifetime)
        {
            throw new ArgumentOutOfRangeException(nameof(absoluteLifetime), "Las duraciones del token no son válidas.");
        }

        var issuedAt = now.ToUniversalTime();
        var token = new RefreshToken
        {
            SubjectType = subjectType,
            SubjectId = subjectId,
            TenantId = tenantId,
            DeviceId = deviceId is null ? null : Driver.NormalizeDeviceId(deviceId),
            SecurityStamp = RequiredStamp(securityStamp),
            TokenHash = RequiredHash(tokenHash),
            ExpiresAt = issuedAt + slidingLifetime,
            AbsoluteExpiresAt = issuedAt + absoluteLifetime,
        };
        token.FamilyId = token.Id;
        return token;
    }

    public RefreshToken Successor(byte[] tokenHash, DateTimeOffset now, TimeSpan slidingLifetime)
    {
        if (slidingLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(slidingLifetime));
        }

        var issuedAt = now.ToUniversalTime();
        var sliding = issuedAt + slidingLifetime;
        return new RefreshToken
        {
            FamilyId = FamilyId,
            SubjectType = SubjectType,
            SubjectId = SubjectId,
            TenantId = TenantId,
            DeviceId = DeviceId,
            SecurityStamp = SecurityStamp,
            TokenHash = RequiredHash(tokenHash),
            ExpiresAt = sliding < AbsoluteExpiresAt ? sliding : AbsoluteExpiresAt,
            AbsoluteExpiresAt = AbsoluteExpiresAt,
        };
    }

    public RefreshTokenUse ClassifyUse(
        DateTimeOffset now,
        string? deviceId,
        TimeSpan driverGracePeriod,
        TimeSpan concurrencyWindow)
    {
        if (RevokedAt is not null)
        {
            return RefreshTokenUse.Revoked;
        }

        if (RotatedAt is { } rotatedAt)
        {
            var sameHolder = SubjectType == TokenSubjectType.User
                || (DeviceId is not null && string.Equals(DeviceId, deviceId?.Trim(), StringComparison.Ordinal));
            var elapsed = now - rotatedAt;
            if (sameHolder && elapsed <= concurrencyWindow)
            {
                return RefreshTokenUse.RotatedConcurrently;
            }

            return sameHolder && SubjectType == TokenSubjectType.Driver && elapsed <= driverGracePeriod
                ? RefreshTokenUse.ReplayedWithinGrace
                : RefreshTokenUse.Replayed;
        }

        return now >= ExpiresAt || now >= AbsoluteExpiresAt ? RefreshTokenUse.Expired : RefreshTokenUse.Active;
    }

    private static byte[] RequiredHash(byte[]? tokenHash) =>
        tokenHash is { Length: TokenHashLength }
            ? tokenHash
            : throw new ArgumentException($"El hash del token debe tener {TokenHashLength} bytes.", nameof(tokenHash));

    private static string RequiredStamp(string? securityStamp) =>
        string.IsNullOrWhiteSpace(securityStamp) || securityStamp.Length > Common.SecurityStamp.MaxLength
            ? throw new ArgumentException("El sello de seguridad no es válido.", nameof(securityStamp))
            : securityStamp;
}
