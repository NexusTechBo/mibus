using System.Text;
using MiBus.Api.Auth;
using MiBus.Application.Identity;
using MiBus.Domain.Identity;
using MiBus.UnitTests.Tracking;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace MiBus.UnitTests.Identity;

public sealed class JwtTokenIssuerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);

    private readonly ManualTimeProvider _clock = new(Now);
    private readonly JwtOptions _options = new() { SigningKey = Convert.ToBase64String(Encoding.UTF8.GetBytes("unit-test-signing-key-32-bytes!!")) };

    private JwtTokenIssuer Issuer => new(Options.Create(_options), _clock);

    [Fact]
    public async Task Challenge_RoundTrips_AndExpiresAfterFiveMinutes()
    {
        var userId = Guid.NewGuid();
        var challenge = Issuer.IssueChallenge(userId, ChallengePurpose.MfaSetup, "ABCD");

        var valid = await Issuer.ReadChallengeAsync(challenge.Value, TestContext.Current.CancellationToken);
        _clock.Now = Now.AddMinutes(5).AddSeconds(31);
        var expired = await Issuer.ReadChallengeAsync(challenge.Value, TestContext.Current.CancellationToken);

        Assert.Equal(new ChallengeTicket(userId, ChallengePurpose.MfaSetup, "ABCD"), valid);
        Assert.Equal(Now.AddMinutes(5), challenge.ExpiresAt);
        Assert.Null(expired);
    }

    [Fact]
    public async Task AccessToken_IsNotAcceptedAsAChallenge()
    {
        var access = Issuer.IssuePanelAccessToken(Guid.NewGuid(), Guid.NewGuid(), UserRole.TenantAdmin);

        Assert.Null(await Issuer.ReadChallengeAsync(access.Value, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Challenge_SignedWithAnotherKey_IsRejected()
    {
        var other = new JwtTokenIssuer(
            Options.Create(new JwtOptions { SigningKey = Convert.ToBase64String(Encoding.UTF8.GetBytes("another-signing-key-of-32-bytes!")) }),
            _clock);
        var challenge = other.IssueChallenge(Guid.NewGuid(), ChallengePurpose.Mfa, "ABCD");

        Assert.Null(await Issuer.ReadChallengeAsync(challenge.Value, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void PanelAccessToken_HasTheAgreedClaims()
    {
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        var token = new JsonWebToken(Issuer.IssuePanelAccessToken(userId, tenantId, UserRole.TenantOperator).Value);
        var platform = new JsonWebToken(Issuer.IssuePanelAccessToken(userId, null, UserRole.PlatformAdmin).Value);

        Assert.Equal("mibus-api", token.Issuer);
        Assert.Equal(["mibus-panel"], token.Audiences);
        Assert.Equal(userId.ToString(), token.Subject);
        Assert.Equal(tenantId.ToString(), token.GetClaim("tenant_id").Value);
        Assert.Equal("TenantOperator", token.GetClaim("role").Value);
        Assert.False(string.IsNullOrEmpty(token.Id));
        Assert.Equal(Now.AddMinutes(15).UtcDateTime, token.ValidTo);
        Assert.Equal("HS256", token.Alg);
        Assert.False(platform.TryGetClaim("tenant_id", out _));
    }

    [Fact]
    public void DriverAccessToken_HasDriverAndDeviceButNoBus()
    {
        var token = new JsonWebToken(Issuer.IssueDriverAccessToken(Guid.NewGuid(), Guid.NewGuid(), "phone-1").Value);

        Assert.Equal(["mibus-driver"], token.Audiences);
        Assert.Equal("Driver", token.GetClaim("role").Value);
        Assert.Equal("phone-1", token.GetClaim("device_id").Value);
        Assert.Equal(token.Subject, token.GetClaim("driver_id").Value);
        Assert.False(token.TryGetClaim("bus_id", out _));
        Assert.False(token.TryGetClaim("line_id", out _));
        Assert.False(token.TryGetClaim("direction", out _));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("bm8tZXMtbGFyZ2E=", false)]
    [InlineData("no base64", false)]
    [InlineData("dW5pdC10ZXN0LXNpZ25pbmcta2V5LTMyLWJ5dGVzISE=", true)]
    public void SigningKey_MustBeAtLeast256Bits(string? key, bool valid) =>
        Assert.Equal(valid, new JwtOptions { SigningKey = key }.HasValidSigningKey());

    [Fact]
    public void DevelopmentKeys_MatchAppsettingsDevelopment()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "src", "MiBus.Api", "appsettings.Development.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        using var settings = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(directory.FullName, "backend", "src", "MiBus.Api", "appsettings.Development.json")));
        var auth = settings.RootElement.GetProperty("Auth");

        Assert.Equal(DevelopmentAuthKeys.JwtSigningKey, auth.GetProperty("Jwt").GetProperty("SigningKey").GetString());
        Assert.Equal(DevelopmentAuthKeys.TotpEncryptionKey, auth.GetProperty("TotpEncryptionKey").GetString());
        Assert.True(DevelopmentAuthKeys.IsDevelopmentKey(" " + DevelopmentAuthKeys.JwtSigningKey));
        Assert.False(DevelopmentAuthKeys.IsDevelopmentKey(Convert.ToBase64String(new byte[32])));
    }

    [Theory]
    [InlineData("Bearer poc-bus-1", "", "PocDevice")]
    [InlineData("Bearer a.b.c", "", "Bearer")]
    [InlineData(null, "?access_token=poc-bus-1", "PocDevice")]
    [InlineData(null, "?access_token=a.b.c", "Bearer")]
    [InlineData(null, "", "Bearer")]
    public void SchemeSelector_InDevelopment_RoutesOpaqueTokensToThePoc(string? authorization, string query, string expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/hubs/tracking";
        context.Request.QueryString = new QueryString(query.Length == 0 ? null : query);
        if (authorization is not null)
        {
            context.Request.Headers.Authorization = authorization;
        }

        Assert.Equal(expected, AuthenticationSetup.SelectScheme(context, allowPocDevices: true));
        Assert.Equal("Bearer", AuthenticationSetup.SelectScheme(context, allowPocDevices: false));
    }
}
