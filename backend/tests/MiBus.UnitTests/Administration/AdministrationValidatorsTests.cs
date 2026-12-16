using FluentValidation;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Application.Identity.Users;
using MiBus.Application.Organization;
using MiBus.Application.Platform;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;

namespace MiBus.UnitTests.Administration;

public sealed class AdministrationValidatorsTests
{
    private static readonly Guid LineId = Guid.CreateVersion7();

    [Theory]
    [InlineData("#0E6B55")]
    [InlineData("0e6b55")]
    [InlineData(" #abcdef ")]
    public void CreateLine_AcceptsHexColors(string color) =>
        Assert.True(new CreateLineRequestValidator().Validate(new CreateLineRequest("105", "Cala Cala", color)).IsValid);

    [Theory]
    [InlineData("", "Cala Cala", "#000000", "Code")]
    [InlineData("105", "", "#000000", "Name")]
    [InlineData("105", "Cala Cala", "verde", "Color")]
    [InlineData("105", "Cala Cala", "#12345", "Color")]
    public void CreateLine_RejectsInvalidFields(string code, string name, string color, string property)
    {
        var result = new CreateLineRequestValidator().Validate(new CreateLineRequest(code, name, color));

        Assert.Contains(result.Errors, error => error.PropertyName == property);
    }

    [Fact]
    public void SaveBus_AcceptsAValidBus() =>
        Assert.True(new SaveBusRequestValidator().Validate(Bus()).IsValid);

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void SaveBus_RejectsCapacityOutOfRange(int capacity)
    {
        var result = new SaveBusRequestValidator().Validate(Bus() with { Capacity = capacity });

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(SaveBusRequest.Capacity), error.PropertyName);
        Assert.Equal("La capacidad debe estar entre 1 y 100 pasajeros.", error.ErrorMessage);
    }

    [Fact]
    public void SaveBus_RejectsEmptyIdsAndUnknownEnums()
    {
        var result = new SaveBusRequestValidator().Validate(Bus() with
        {
            LineId = Guid.Empty,
            OwnerId = Guid.Empty,
            VehicleType = (VehicleType)42,
            Status = (BusStatus)42,
            Plate = " ",
        });

        Assert.Equal(
            ["LineId", "OwnerId", "Plate", "Status", "VehicleType"],
            result.Errors.Select(error => error.PropertyName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CreateDriver_RequiresTheLicenseExpiryDate()
    {
        var result = new CreateDriverRequestValidator().Validate(
            new CreateDriverRequest("Carlos Mamani", "7000001", "70000001", "LIC-1", "C", default));

        Assert.Equal("Ingrese la fecha de vencimiento de la licencia.", Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public void SaveOwner_AllowsMissingCiAndPhone() =>
        Assert.True(new SaveOwnerRequestValidator().Validate(new SaveOwnerRequest("Juan Pérez")).IsValid);

    [Theory]
    [InlineData(UserRole.TenantAdmin, true)]
    [InlineData(UserRole.TenantOperator, true)]
    [InlineData(UserRole.PlatformAdmin, false)]
    public void CreateUser_OnlyAcceptsTenantRoles(UserRole role, bool valid) =>
        Assert.Equal(valid, new CreateUserRequestValidator().Validate(new CreateUserRequest("ana@central.bo", "Ana", role)).IsValid);

    [Theory]
    [InlineData("no-es-correo")]
    [InlineData("")]
    public void CreateUser_RejectsInvalidEmails(string email)
    {
        var result = new CreateUserRequestValidator().Validate(new CreateUserRequest(email, "Ana", UserRole.TenantOperator));

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(CreateUserRequest.Email));
    }

    [Theory]
    [InlineData("central-norte", true)]
    [InlineData("Central-Norte", true)]
    [InlineData("central norte", false)]
    [InlineData("-central", false)]
    [InlineData("central--norte", false)]
    public void CreateTenant_ValidatesTheSlug(string slug, bool valid)
    {
        var request = new CreateTenantRequest("Central Norte", slug, new TenantAdminRequest("admin@norte.bo", "Ana"));

        Assert.Equal(valid, new CreateTenantRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void CreateTenant_ValidatesTheNestedAdmin()
    {
        var request = new CreateTenantRequest("Central Norte", "central-norte", new TenantAdminRequest("x", ""));

        var properties = new CreateTenantRequestValidator().Validate(request).Errors.Select(error => error.PropertyName).ToList();

        Assert.Contains("Admin.Email", properties);
        Assert.Contains("Admin.FullName", properties);
    }

    [Fact]
    public void UpdateTenant_RejectsUnknownStatus() =>
        Assert.False(new UpdateTenantRequestValidator().Validate(new UpdateTenantRequest("Central", (TenantStatus)9, 1)).IsValid);

    [Fact]
    public void UpdateRequests_WithoutVersion_AreRejectedOnVersion()
    {
        var line = new UpdateLineRequestValidator().Validate(new UpdateLineRequest("7A", "Línea 7A", "#0E6B55", true, 0));
        var user = new UpdateUserRequestValidator().Validate(new UpdateUserRequest("Ana", UserRole.TenantOperator, UserStatus.Active, 0));
        var tenant = new UpdateTenantRequestValidator().Validate(new UpdateTenantRequest("Central", TenantStatus.Active, 0));

        Assert.All([line, user, tenant], result => Assert.Equal(["Version"], result.Errors.Select(error => error.PropertyName)));
    }

    [Fact]
    public void UpdateRequests_WithVersion_AreValid()
    {
        Assert.True(new UpdateLineRequestValidator().Validate(new UpdateLineRequest("7A", "Línea 7A", "#0E6B55", true, 42)).IsValid);
        Assert.True(new UpdateUserRequestValidator().Validate(new UpdateUserRequest("Ana", UserRole.TenantOperator, UserStatus.Active, 42)).IsValid);
        Assert.True(new UpdateTenantRequestValidator().Validate(new UpdateTenantRequest("Central", TenantStatus.Active, 42)).IsValid);
    }

    [Theory]
    [InlineData(null, null, 1, PageRequest.DefaultPageSize)]
    [InlineData(3, 100, 3, 100)]
    public void PageRequest_AppliesDefaultsAndLimits(int? page, int? pageSize, int expectedPage, int expectedSize)
    {
        var request = PageRequest.Create(page, pageSize);

        Assert.Equal(expectedPage, request.Page);
        Assert.Equal(expectedSize, request.PageSize);
        Assert.Equal((expectedPage - 1) * expectedSize, request.Skip);
    }

    [Theory]
    [InlineData(0, 10, "page")]
    [InlineData(1, 0, "pageSize")]
    [InlineData(1, 101, "pageSize")]
    [InlineData(PageRequest.MaxPage + 1, 10, "page")]
    [InlineData(int.MaxValue, 100, "page")]
    public void PageRequest_RejectsOutOfRangeValues(int page, int pageSize, string property)
    {
        var error = Assert.Throws<ValidationException>(() => PageRequest.Create(page, pageSize));

        Assert.Equal(property, Assert.Single(error.Errors).PropertyName);
    }

    [Fact]
    public void PageRequest_LastAllowedPage_HasAnOffsetWithoutOverflow() =>
        Assert.Equal((PageRequest.MaxPage - 1) * PageRequest.MaxPageSize, PageRequest.Create(PageRequest.MaxPage, PageRequest.MaxPageSize).Skip);

    [Fact]
    public void SearchTerm_IsTrimmedLoweredAndLimited()
    {
        Assert.Null(RequestErrors.SearchTerm("   "));
        Assert.Equal("cala cala", RequestErrors.SearchTerm("  Cala Cala "));
        Assert.Equal("1234abc", RequestErrors.CompactCode("1234 - abc"));
        Assert.Throws<ValidationException>(() => RequestErrors.SearchTerm(new string('x', RequestErrors.MaxSearchLength + 1)));
    }

    private static SaveBusRequest Bus() => new(LineId, "1234-ABC", "12", VehicleType.Micro, 30, BusStatus.Active);
}
