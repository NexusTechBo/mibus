using MiBus.Domain.Common;
using MiBus.Domain.Identity;

namespace MiBus.UnitTests.Domain;

public sealed class LoginStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void User_TotpSteps_CannotBeReusedOrGoBackwards()
    {
        var user = User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash");
        user.StartTotpEnrollment("v1:secreto");
        user.CompleteTotpEnrollment(100, Now);

        Assert.True(user.IsTotpEnabled());
        Assert.False(user.TryUseTotpStep(100));
        Assert.False(user.TryUseTotpStep(99));
        Assert.True(user.TryUseTotpStep(101));
        Assert.Equal(101, user.TotpLastStep);
        Assert.Throws<DomainException>(() => user.StartTotpEnrollment("v1:otro"));
    }

    [Fact]
    public void User_CompletingEnrollmentWithoutSecret_Throws()
    {
        var user = User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash");

        Assert.Throws<DomainException>(() => user.CompleteTotpEnrollment(1, Now));
    }
}
