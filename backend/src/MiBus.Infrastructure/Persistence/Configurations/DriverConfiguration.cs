using MiBus.Application.Persistence;
using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class DriverConfiguration : IEntityTypeConfiguration<Driver>
{
    public void Configure(EntityTypeBuilder<Driver> builder)
    {
        builder.ToTable("drivers", t => t.HasCheckConstraint("ck_drivers_failed_login_count", "failed_login_count >= 0"));
        builder.HasKey(d => d.Id);
        builder.Property<uint>(ConcurrencyToken.Property).IsRowVersion();
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.FullName).HasMaxLength(Driver.FullNameMaxLength);
        builder.Property(d => d.Ci).HasMaxLength(FleetText.CiMaxLength);
        builder.Property(d => d.Phone).HasMaxLength(FleetText.PhoneMaxLength);
        builder.Property(d => d.LicenseNumber).HasMaxLength(FleetText.LicenseNumberMaxLength);
        builder.Property(d => d.LicenseCategory).HasMaxLength(FleetText.LicenseCategoryMaxLength);
        builder.Property(d => d.PinHash).HasMaxLength(Driver.PinHashMaxLength);
        builder.Property(d => d.DeviceId).HasMaxLength(Driver.DeviceIdMaxLength);
        builder.Property(d => d.DeviceModel).HasMaxLength(Driver.DeviceModelMaxLength);
        builder.Property(d => d.SecurityStamp).HasMaxLength(SecurityStamp.MaxLength);
        builder.HasTextEnum(d => d.Status, "status");

        builder.HasAlternateKey(d => new { d.TenantId, d.Id });
        builder.HasIndex(d => new { d.TenantId, d.Ci }).IsUnique();
        builder.HasIndex(d => d.DeviceId);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(d => d.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
