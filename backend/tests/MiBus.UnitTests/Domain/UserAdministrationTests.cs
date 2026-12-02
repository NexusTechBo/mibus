using MiBus.Domain.Identity;

namespace MiBus.UnitTests.Domain;

public sealed class UserAdministrationTests
{
    [Fact]
    public void CreateTenantUser_WithTenant_AssignsIt()
    {
        var tenantId = Guid.CreateVersion7();

        var user = User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash", tenantId);

        Assert.Equal(tenantId, user.TenantId);
        Assert.True(user.MustChangePassword);
    }

    [Fact]
    public void CreateTenantUser_WithEmptyTenant_Throws() =>
        Assert.Throws<ArgumentException>(() =>
            User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash", Guid.Empty));

    [Fact]
    public void ResetAccess_ClearsTotpAndLockout_RequiresANewPasswordAndRotatesTheStamp()
    {
        var user = User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash");
        user.SetPassword("definitiva", mustChangePassword: false);
        user.StartTotpEnrollment("v1:secreto");
        user.CompleteTotpEnrollment(10, DateTimeOffset.UtcNow);
        var stamp = user.SecurityStamp;

        user.ResetAccess("temporal");

        Assert.Equal("temporal", user.PasswordHash);
        Assert.True(user.MustChangePassword);
        Assert.False(user.IsTotpEnabled());
        Assert.Null(user.TotpSecretEnc);
        Assert.Null(user.TotpLastStep);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutUntil);
        Assert.NotEqual(stamp, user.SecurityStamp);
    }
}
