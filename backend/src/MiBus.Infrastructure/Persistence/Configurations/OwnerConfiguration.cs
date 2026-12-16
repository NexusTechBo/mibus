using MiBus.Application.Persistence;
using MiBus.Domain.Fleet;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class OwnerConfiguration : IEntityTypeConfiguration<Owner>
{
    public void Configure(EntityTypeBuilder<Owner> builder)
    {
        builder.ToTable("owners");
        builder.HasKey(o => o.Id);
        builder.Property<uint>(ConcurrencyToken.Property).IsRowVersion();
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.FullName).HasMaxLength(Owner.FullNameMaxLength);
        builder.Property(o => o.Ci).HasMaxLength(FleetText.CiMaxLength);
        builder.Property(o => o.Phone).HasMaxLength(FleetText.PhoneMaxLength);

        builder.HasAlternateKey(o => new { o.TenantId, o.Id });
        builder.HasIndex(o => new { o.TenantId, o.Ci })
            .IsUnique()
            .HasFilter("ci IS NOT NULL");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(o => o.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
