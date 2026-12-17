using MiBus.Application.Persistence;
using MiBus.Domain.Tenancy;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class ZoneConfiguration : IEntityTypeConfiguration<Zone>
{
    public const string Table = "zones";
    public const string PolygonColumnType = "geometry(Polygon,4326)";
    public const string GeometryIndex = "ix_zones_geom";
    public const string ActiveNameIndex = "ix_zones_tenant_id_name_active";

    public void Configure(EntityTypeBuilder<Zone> builder)
    {
        builder.ToTable(Table, t => t.HasCheckConstraint("ck_zones_geom_valid", "ST_IsValid(geom)"));
        builder.HasKey(z => z.Id);
        builder.Property<uint>(ConcurrencyToken.Property).IsRowVersion();
        builder.Property(z => z.Id).ValueGeneratedNever();
        builder.Property(z => z.Name).HasMaxLength(Zone.NameMaxLength);
        builder.Property(z => z.Geometry).HasColumnName("geom").HasColumnType(PolygonColumnType);
        builder.HasTextEnum(z => z.Status, "status");
        builder.Ignore(z => z.IsActive);

        builder.HasAlternateKey(z => new { z.TenantId, z.Id });
        builder.HasIndex(z => z.Geometry).HasDatabaseName(GeometryIndex).HasMethod("gist");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(z => z.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
