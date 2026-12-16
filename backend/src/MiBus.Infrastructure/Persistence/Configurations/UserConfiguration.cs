using MiBus.Domain.Common;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
        {
            t.HasCheckConstraint(
                "ck_users_platform_admin_without_tenant",
                $"(role = '{nameof(UserRole.PlatformAdmin)}') = (tenant_id IS NULL)");
            t.HasCheckConstraint("ck_users_failed_login_count", "failed_login_count >= 0");
        });
        builder.HasKey(u => u.Id);
        builder.HasReadOnlyVersion();
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Email).HasMaxLength(EmailAddress.MaxLength);
        builder.Property(u => u.FullName).HasMaxLength(User.FullNameMaxLength);
        builder.Property(u => u.PasswordHash).HasMaxLength(User.PasswordHashMaxLength);
        builder.Property(u => u.TotpSecretEnc).HasMaxLength(User.TotpSecretMaxLength);
        builder.Property(u => u.SecurityStamp).HasMaxLength(SecurityStamp.MaxLength);
        builder.Property(u => u.TotpLastStep).IsConcurrencyToken();
        builder.HasTextEnum(u => u.Role, "role");
        builder.HasTextEnum(u => u.Status, "status");

        builder.HasIndex(u => u.Email).IsUnique();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
