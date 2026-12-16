using MiBus.Application.Persistence;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class LineConfiguration : IEntityTypeConfiguration<Line>
{
    public void Configure(EntityTypeBuilder<Line> builder)
    {
        builder.ToTable("lines");
        builder.HasKey(l => l.Id);
        builder.Property<uint>(ConcurrencyToken.Property).IsRowVersion();
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Code).HasMaxLength(Line.CodeMaxLength);
        builder.Property(l => l.Name).HasMaxLength(Line.NameMaxLength);
        builder.Property(l => l.Color).HasMaxLength(Line.ColorLength);

        builder.HasAlternateKey(l => new { l.TenantId, l.Id });
        builder.HasIndex(l => new { l.TenantId, l.Code }).IsUnique();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(l => l.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
