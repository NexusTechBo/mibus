using MiBus.Application.Persistence;
using MiBus.Domain.Fleet;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class BusConfiguration : IEntityTypeConfiguration<Bus>
{
    private const string NotRetired = $"status <> '{nameof(BusStatus.Retired)}'";

    public void Configure(EntityTypeBuilder<Bus> builder)
    {
        builder.ToTable("buses", t => t.HasCheckConstraint(
            "ck_buses_capacity",
            $"capacity BETWEEN {Bus.MinCapacity} AND {Bus.MaxCapacity}"));
        builder.HasKey(b => b.Id);
        builder.Property<uint>(ConcurrencyToken.Property).IsRowVersion();
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Plate).HasMaxLength(FleetText.PlateMaxLength);
        builder.Property(b => b.InternalNumber).HasMaxLength(FleetText.InternalNumberMaxLength);
        builder.HasTextEnum(b => b.VehicleType, "vehicle_type");
        builder.HasTextEnum(b => b.Status, "status");

        builder.HasAlternateKey(b => new { b.TenantId, b.Id });
        builder.HasIndex(b => b.Plate)
            .IsUnique()
            .HasFilter(NotRetired);
        builder.HasIndex(b => new { b.TenantId, b.LineId, b.InternalNumber })
            .IsUnique()
            .HasFilter(NotRetired);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(b => b.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Line>()
            .WithMany()
            .HasForeignKey(b => new { b.TenantId, b.LineId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Owner>()
            .WithMany()
            .HasForeignKey(b => new { b.TenantId, b.OwnerId })
            .HasPrincipalKey(o => new { o.TenantId, o.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
