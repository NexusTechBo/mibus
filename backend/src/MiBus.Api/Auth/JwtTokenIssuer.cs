using System.Globalization;
using MiBus.Application.Identity;
using MiBus.Domain.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MiBus.Api.Auth;

internal sealed class JwtTokenIssuer(IOptions<JwtOptions> options, TimeProvider timeProvider) : IAuthTokenIssuer
{
    private static readonly JsonWebTokenHandler Handler = new() { SetDefaultTimesOnTokenCreation = false, MapInboundClaims = false };

    private JwtOptions Options => options.Value;

    public IssuedToken IssuePanelAccessToken(Guid userId, Guid? tenantId, UserRole role)
    {
        var claims = new Dictionary<string, object> { [AuthClaimTypes.Role] = role.ToString() };
        if (tenantId is { } tenant)
        {
            claims[AuthClaimTypes.TenantId] = tenant.ToString();
        }

        return Issue(userId, AuthAudiences.Panel, Options.AccessTokenLifetime, claims);
    }

    public IssuedToken IssueDriverAccessToken(Guid driverId, Guid tenantId, string deviceId) =>
        Issue(driverId, AuthAudiences.Driver, Options.AccessTokenLifetime, new Dictionary<string, object>
        {
            [AuthClaimTypes.Role] = DriverClaims.DriverRole,
            [AuthClaimTypes.TenantId] = tenantId.ToString(),
            [AuthClaimTypes.DriverId] = driverId.ToString(),
            [AuthClaimTypes.DeviceId] = deviceId,
        });

    public IssuedToken IssueChallenge(Guid userId, ChallengePurpose purpose, string stampFingerprint) =>
        Issue(userId, AuthAudiences.Challenge, Options.ChallengeLifetime, new Dictionary<string, object>
        {
            [AuthClaimTypes.Purpose] = purpose.ToString(),
            [AuthClaimTypes.StampFingerprint] = stampFingerprint,
        });

    public async Task<ChallengeTicket?> ReadChallengeAsync(string challengeToken, CancellationToken cancellationToken)
    {
        var result = await Handler.ValidateTokenAsync(challengeToken, ValidationParameters(Options, timeProvider, AuthAudiences.Challenge));
        if (!result.IsValid
            || !TryGetString(result.Claims, AuthClaimTypes.Subject, out var subject)
            || !Guid.TryParse(subject, CultureInfo.InvariantCulture, out var userId)
            || !TryGetString(result.Claims, AuthClaimTypes.Purpose, out var purposeText)
            || !Enum.TryParse<ChallengePurpose>(purposeText, ignoreCase: false, out var purpose)
            || !Enum.IsDefined(purpose)
            || !TryGetString(result.Claims, AuthClaimTypes.StampFingerprint, out var fingerprint))
        {
            return null;
        }

        return new ChallengeTicket(userId, purpose, fingerprint);
    }

    public static TokenValidationParameters ValidationParameters(JwtOptions options, TimeProvider timeProvider, params string[] audiences) => new()
    {
        ValidIssuer = JwtOptions.Issuer,
        ValidAudiences = audiences,
        IssuerSigningKey = options.GetSigningKey(),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ClockSkew = JwtOptions.ClockSkew,
        LifetimeValidator = (notBefore, expires, _, _) => IsWithinLifetime(notBefore, expires, timeProvider.GetUtcNow().UtcDateTime),
        NameClaimType = AuthClaimTypes.Subject,
        RoleClaimType = AuthClaimTypes.Role,
    };

    private static bool IsWithinLifetime(DateTime? notBefore, DateTime? expires, DateTime now) =>
        expires is { } expiresAt
        && expiresAt > now - JwtOptions.ClockSkew
        && (notBefore is not { } notBeforeAt || notBeforeAt <= now + JwtOptions.ClockSkew);

    private IssuedToken Issue(Guid subject, string audience, TimeSpan lifetime, Dictionary<string, object> claims)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds());
        var expires = now + lifetime;
        claims[AuthClaimTypes.Subject] = subject.ToString();
        claims[AuthClaimTypes.JwtId] = Guid.NewGuid().ToString("N");

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = JwtOptions.Issuer,
            Audience = audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(Options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        };

        return new IssuedToken(Handler.CreateToken(descriptor), expires);
    }

    private static bool TryGetString(IDictionary<string, object> claims, string type, out string value)
    {
        value = claims.TryGetValue(type, out var raw) ? raw as string ?? string.Empty : string.Empty;
        return value.Length > 0;
    }
}
