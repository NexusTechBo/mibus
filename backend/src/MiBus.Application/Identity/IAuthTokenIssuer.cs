using MiBus.Domain.Identity;

namespace MiBus.Application.Identity;

public interface IAuthTokenIssuer
{
    IssuedToken IssuePanelAccessToken(Guid userId, Guid? tenantId, UserRole role);

    IssuedToken IssueDriverAccessToken(Guid driverId, Guid tenantId, string deviceId);

    IssuedToken IssueChallenge(Guid userId, ChallengePurpose purpose, string stampFingerprint);

    Task<ChallengeTicket?> ReadChallengeAsync(string challengeToken, CancellationToken cancellationToken);
}

public sealed record IssuedToken(string Value, DateTimeOffset ExpiresAt);

public sealed record ChallengeTicket(Guid UserId, ChallengePurpose Purpose, string StampFingerprint);

public enum ChallengePurpose
{
    Mfa,

    MfaSetup,

    PasswordInitial,
}
