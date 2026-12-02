using MiBus.Domain.Auditing;
using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;

namespace MiBus.UnitTests.Domain;

public sealed class EntityRulesTests
{
    private static readonly Guid LineId = Guid.CreateVersion7();

    private static Bus NewBus(int capacity = 30) =>
        Bus.Create(LineId, null, "1234ABC", "12", VehicleType.Micro, capacity);

    private static Driver NewDriver() =>
        Driver.Create("Pedro Mamani", "7654321", "70000000", "lic-1", "c", new DateOnly(2030, 1, 1), "pin-hash");

    [Fact]
    public void NewEntities_HaveVersion7Ids()
    {
        Assert.Equal(7, NewBus().Id.Version);
        Assert.Equal(7, Tenant.Create("Central", "central").Id.Version);
        Assert.Equal(7, AuditLog.Record(ActorType.System, null, "a", "b", null, null).Id.Version);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void Bus_CapacityWithinRange_IsAccepted(int capacity) =>
        Assert.Equal(capacity, NewBus(capacity).Capacity);

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-5)]
    public void Bus_CapacityOutOfRange_Throws(int capacity) =>
        Assert.Throws<DomainException>(() => NewBus(capacity));

    [Fact]
    public void Bus_RequiresLineAndRejectsEmptyOwner()
    {
        Assert.Throws<DomainException>(() => Bus.Create(Guid.Empty, null, "1234ABC", "12", VehicleType.Micro, 30));
        Assert.Throws<DomainException>(() => Bus.Create(LineId, Guid.Empty, "1234ABC", "12", VehicleType.Micro, 30));
        Assert.Throws<DomainException>(() => Bus.Create(LineId, null, "1234ABC", "12", (VehicleType)99, 30));
    }

    [Fact]
    public void Bus_OwnerIsOptional() => Assert.Null(NewBus().OwnerId);

    [Fact]
    public void Bus_StatusTransitions()
    {
        var bus = NewBus();
        Assert.Equal(BusStatus.Active, bus.Status);

        Assert.Throws<DomainException>(bus.ReturnToService);
        bus.SendToWorkshop();
        Assert.Equal(BusStatus.Workshop, bus.Status);
        Assert.Throws<DomainException>(bus.SendToWorkshop);
        bus.ReturnToService();
        Assert.Equal(BusStatus.Active, bus.Status);

        bus.Retire();
        Assert.Equal(BusStatus.Retired, bus.Status);
        Assert.Throws<DomainException>(bus.Retire);
        Assert.Throws<DomainException>(bus.SendToWorkshop);
        Assert.Throws<DomainException>(() => bus.UpdateDetails("1234ABC", "12", VehicleType.Micro, 30));
        Assert.Throws<DomainException>(() => bus.AssignLine(Guid.CreateVersion7()));
    }

    [Fact]
    public void Tenant_StatusTransitions()
    {
        var tenant = Tenant.Create("Central Norte", "central-norte");

        Assert.Throws<DomainException>(tenant.Reactivate);
        tenant.Suspend();
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Throws<DomainException>(tenant.Suspend);
        tenant.Reactivate();
        Assert.Equal(TenantStatus.Active, tenant.Status);
    }

    [Fact]
    public void Driver_IsNormalizedAndStartsActive()
    {
        var driver = NewDriver();

        Assert.Equal("LIC-1", driver.LicenseNumber);
        Assert.Equal("C", driver.LicenseCategory);
        Assert.Equal(DriverStatus.Active, driver.Status);
        Assert.False(string.IsNullOrEmpty(driver.SecurityStamp));
    }

    [Fact]
    public void Driver_SuspendAndReactivate_RotateStampAndValidateTransitions()
    {
        var driver = NewDriver();
        var stamp = driver.SecurityStamp;

        Assert.Throws<DomainException>(driver.Reactivate);
        driver.Suspend();
        Assert.NotEqual(stamp, driver.SecurityStamp);
        Assert.Throws<DomainException>(driver.Suspend);
        driver.Reactivate();
        Assert.Equal(DriverStatus.Active, driver.Status);
    }

    [Fact]
    public void Driver_DeviceBinding()
    {
        var driver = NewDriver();
        var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-4));

        driver.BindDevice(" android-abc ", "  Pixel   10 ", now);

        Assert.Equal("android-abc", driver.DeviceId);
        Assert.Equal("Pixel 10", driver.DeviceModel);
        Assert.Equal(TimeSpan.Zero, driver.DeviceBoundAt!.Value.Offset);

        driver.UnbindDevice();
        Assert.Null(driver.DeviceId);
        Assert.Null(driver.DeviceBoundAt);
    }

    [Fact]
    public void Driver_BindingADifferentDevice_RotatesTheSecurityStamp()
    {
        var driver = NewDriver();
        var now = DateTimeOffset.UtcNow;
        driver.BindDevice("Device-A", null, now);
        var stamp = driver.SecurityStamp;

        driver.BindDevice(" Device-A ", "Otro modelo", now);
        Assert.Equal(stamp, driver.SecurityStamp);

        driver.BindDevice("device-a", null, now);
        Assert.NotEqual(stamp, driver.SecurityStamp);
        Assert.Equal("device-a", driver.DeviceId);
    }

    [Fact]
    public void Driver_DeviceId_IsOpaqueButBounded()
    {
        var driver = NewDriver();

        Assert.Throws<DomainException>(() => driver.BindDevice("   ", null, DateTimeOffset.UtcNow));
        Assert.Throws<DomainException>(() => driver.BindDevice(new string('a', Driver.DeviceIdMaxLength + 1), null, DateTimeOffset.UtcNow));
        driver.BindDevice("AbC:12/xy z", null, DateTimeOffset.UtcNow);
        Assert.Equal("AbC:12/xy z", driver.DeviceId);
    }

    [Fact]
    public void Driver_LicenseExpiry()
    {
        var driver = NewDriver();

        Assert.False(driver.IsLicenseExpired(new DateOnly(2030, 1, 1)));
        Assert.True(driver.IsLicenseExpired(new DateOnly(2030, 1, 2)));
        Assert.Throws<DomainException>(() =>
            Driver.Create("Pedro", "1", "7", "L", "C", default, "pin-hash"));
    }

    [Fact]
    public void User_TenantUserRequiresTenantRole()
    {
        Assert.Throws<DomainException>(() =>
            User.CreateTenantUser("a@b.bo", "Ana", UserRole.PlatformAdmin, "hash"));

        var user = User.CreateTenantUser(" Ana@B.BO ", "Ana", UserRole.TenantOperator, "hash");
        Assert.Equal("ana@b.bo", user.Email);
        Assert.True(user.MustChangePassword);
        Assert.Null(user.TenantId);
    }

    [Fact]
    public void User_PlatformAdminRoleCannotChange()
    {
        var admin = User.CreatePlatformAdmin("root@mibus.bo", "Raíz", "hash");

        Assert.Throws<DomainException>(() => admin.ChangeRole(UserRole.TenantAdmin));
    }

    [Fact]
    public void User_ChangeRoleAndDisable_RotateSecurityStamp()
    {
        var user = User.CreateTenantUser("op@b.bo", "Op", UserRole.TenantOperator, "hash");
        var stamp = user.SecurityStamp;

        user.ChangeRole(UserRole.TenantAdmin);
        Assert.NotEqual(stamp, user.SecurityStamp);

        stamp = user.SecurityStamp;
        user.Disable();
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.Throws<DomainException>(user.Disable);
        user.Enable();
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Throws<DomainException>(user.Enable);
    }

    [Fact]
    public void AuditLog_ValidatesActorAndJson()
    {
        Assert.Throws<ArgumentException>(() => AuditLog.Record(ActorType.System, Guid.CreateVersion7(), "a", "b", null, null));
        Assert.Throws<ArgumentException>(() => AuditLog.Record(ActorType.User, null, "a", "b", null, null));
        Assert.Throws<ArgumentException>(() => AuditLog.Record(ActorType.User, Guid.CreateVersion7(), "a", "b", null, "{no-json"));

        var log = AuditLog.Record(ActorType.User, Guid.CreateVersion7(), " fare.publish ", "fare_tables", null, """{"v":2}""");
        Assert.Equal("fare.publish", log.Action);
    }
}
