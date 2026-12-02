using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", t =>
        {
            t.HasCheckConstraint("ck_refresh_tokens_token_hash", $"octet_length(token_hash) = {RefreshToken.TokenHashLength}");
            t.HasCheckConstraint("ck_refresh_tokens_expiry", "expires_at <= absolute_expires_at");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasTextEnum(r => r.SubjectType, "subject_type");
        builder.Property(r => r.TokenHash).HasColumnType("bytea");
        builder.Property(r => r.DeviceId).HasMaxLength(Driver.DeviceIdMaxLength);
        builder.Property(r => r.SecurityStamp).HasMaxLength(SecurityStamp.MaxLength);

        builder.HasIndex(r => r.TokenHash).IsUnique();
        builder.HasIndex(r => r.FamilyId);
        builder.HasIndex(r => new { r.SubjectType, r.SubjectId });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(r => r.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
