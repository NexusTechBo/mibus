using System.Security.Claims;
using MiBus.Api.Tenancy;
using Microsoft.AspNetCore.Http;

namespace MiBus.UnitTests.Tenancy;

public sealed class HttpTenantContextTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public void WithoutHttpContext_IsNotResolved()
    {
        var context = new HttpTenantContext(new HttpContextAccessor());

        Assert.Null(context.TenantId);
        Assert.False(context.IsResolved);
    }

    [Fact]
    public void AuthenticatedWithOneValidClaim_IsResolved()
    {
        var context = For(authenticated: true, Tenant.ToString());

        Assert.Equal(Tenant, context.TenantId);
        Assert.True(context.IsResolved);
    }

    [Fact]
    public void Unauthenticated_IsNotResolvedEvenWithClaim() =>
        AssertNotResolved(For(authenticated: false, Tenant.ToString()));

    [Theory]
    [InlineData("no-es-un-guid")]
    [InlineData("")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void InvalidOrEmptyClaim_IsNotResolved(string value) =>
        AssertNotResolved(For(authenticated: true, value));

    [Fact]
    public void MissingClaim_IsNotResolved() =>
        AssertNotResolved(For(authenticated: true));

    [Fact]
    public void DuplicatedClaim_IsNotResolvedEvenWithTheSameValue()
    {
        AssertNotResolved(For(authenticated: true, Tenant.ToString(), Tenant.ToString()));
        AssertNotResolved(For(authenticated: true, Tenant.ToString(), Guid.CreateVersion7().ToString()));
    }

    [Fact]
    public void Override_WithoutHttpContext_ResolvesTheTenantOnlyInsideItsScope()
    {
        var context = new HttpTenantContext(new HttpContextAccessor());

        using (context.Override(Tenant))
        {
            Assert.Equal(Tenant, context.TenantId);
            Assert.True(context.IsResolved);
        }

        AssertNotResolved(context);
    }

    [Fact]
    public void Override_CannotBeNestedOrEmpty()
    {
        var context = new HttpTenantContext(new HttpContextAccessor());

        Assert.Throws<ArgumentException>(() => context.Override(Guid.Empty));
        using var scope = context.Override(Tenant);
        Assert.Throws<InvalidOperationException>(() => context.Override(Tenant));
        Assert.Throws<InvalidOperationException>(() => context.Override(Guid.CreateVersion7()));
        Assert.Equal(Tenant, context.TenantId);
    }

    [Fact]
    public void Override_WithTheSameTenantAsTheClaim_IsAllowed_ButAnotherTenantIsRejected()
    {
        var context = For(authenticated: true, Tenant.ToString());

        Assert.Throws<InvalidOperationException>(() => context.Override(Guid.CreateVersion7()));
        using var scope = context.Override(Tenant);
        Assert.Equal(Tenant, context.TenantId);
    }

    [Fact]
    public void Override_DisposedTwice_DoesNotClearALaterOverride()
    {
        var context = new HttpTenantContext(new HttpContextAccessor());
        var other = Guid.CreateVersion7();

        var first = context.Override(Tenant);
        first.Dispose();
        using var second = context.Override(other);
        first.Dispose();

        Assert.Equal(other, context.TenantId);
    }

    private static void AssertNotResolved(HttpTenantContext context)
    {
        Assert.Null(context.TenantId);
        Assert.False(context.IsResolved);
    }

    private static HttpTenantContext For(bool authenticated, params string[] tenantClaims)
    {
        var claims = tenantClaims.Select(value => new Claim(HttpTenantContext.TenantIdClaim, value));
        var identity = authenticated ? new ClaimsIdentity(claims, "Test") : new ClaimsIdentity(claims);
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        return new HttpTenantContext(new HttpContextAccessor { HttpContext = httpContext });
    }
}
