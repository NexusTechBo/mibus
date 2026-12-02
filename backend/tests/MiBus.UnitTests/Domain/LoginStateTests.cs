using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;

namespace MiBus.UnitTests.Domain;

public sealed class LoginStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    [Fact]
    public void User_FifthFailure_LocksForFifteenMinutesAndResetsTheCounter()
    {
        var user = User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash");

        var locked = Enumerable.Range(0, 5).Select(_ => user.RegisterFailedLogin(Now, 5, Lockout)).ToList();

        Assert.Equal([false, false, false, false, true], locked);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.True(user.IsLockedOut(Now.AddMinutes(14)));
        Assert.False(user.IsLockedOut(Now.AddMinutes(15)));
    }

    [Fact]
    public void User_SuccessfulLogin_ClearsFailuresAndLockout()
    {
        var user = User.CreateTenantUser("ana@central.bo", "Ana", UserRole.TenantAdmin, "hash");
        user.RegisterFailedLogin(Now, 5, Lockout);

        user.RegisterSuccessfulLogin(Now.AddMinutes(1));

        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutUntil);
        Assert.Equal(Now.AddMinutes(1), user.LastLoginAt);
    }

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

    [Fact]
    public void Driver_FifthFailure_Locks()
    {
        var driver = Driver.Create("Juan", "1234567", "70000000", "L1", "C", new DateOnly(2030, 1, 1), "hash");

        for (var attempt = 0; attempt < 4; attempt++)
        {
            Assert.False(driver.RegisterFailedLogin(Now, 5, Lockout));
        }

        Assert.True(driver.RegisterFailedLogin(Now, 5, Lockout));
        Assert.True(driver.IsLockedOut(Now));
        driver.RegisterSuccessfulLogin(Now);
        Assert.False(driver.IsLockedOut(Now));
    }
}
