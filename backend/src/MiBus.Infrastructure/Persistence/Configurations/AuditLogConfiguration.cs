using MiBus.Domain.Auditing;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasTextEnum(a => a.ActorType, "actor_type");
        builder.Property(a => a.Action).HasMaxLength(AuditLog.ActionMaxLength);
        builder.Property(a => a.Entity).HasMaxLength(AuditLog.EntityMaxLength);
        builder.Property(a => a.Data).HasColumnType("jsonb");

        builder.HasIndex(a => new { a.TenantId, a.CreatedAt });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(a => a.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
