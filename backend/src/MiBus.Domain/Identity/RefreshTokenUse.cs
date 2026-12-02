namespace MiBus.Domain.Identity;

public enum RefreshTokenUse
{
    Active,

    Expired,

    Revoked,

    Replayed,

    ReplayedWithinGrace,

    RotatedConcurrently,
}
