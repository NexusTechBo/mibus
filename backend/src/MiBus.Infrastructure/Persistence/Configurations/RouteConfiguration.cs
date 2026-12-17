using MiBus.Application.Persistence;
using MiBus.Domain.Identity;
using MiBus.Domain.Routes;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class RouteConfiguration : IEntityTypeConfiguration<Route>
{
    public const string Table = "routes";
    public const string LineStringColumnType = "geometry(LineString,4326)";
    public const string DraftPerLineDirectionIndex = "ix_routes_line_id_direction_draft";
    public const string PublishedPerLineDirectionIndex = "ix_routes_line_id_direction_published";
    public const string VersionIndex = "ix_routes_line_id_direction_version";
    public const string GeometryIndex = "ix_routes_geom";
    public const string PublishedDisplayGeographyIndex = "ix_routes_display_geog_published";

    public void Configure(EntityTypeBuilder<Route> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_routes_version", "version >= 1");
            t.HasCheckConstraint("ck_routes_length_m", "length_m > 0");
            t.HasCheckConstraint(
                "ck_routes_published_at",
                $"(status = '{nameof(RouteStatus.Draft)}') = (published_at IS NULL)");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasTextEnum(r => r.Direction, "direction");
        builder.HasTextEnum(r => r.Status, "status").IsConcurrencyToken();
        builder.Property<uint>(ConcurrencyToken.RowVersionProperty)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();
        builder.Property(r => r.Geometry).HasColumnName("geom").HasColumnType(LineStringColumnType);
        builder.Property(r => r.DisplayGeometry).HasColumnName("display_geom").HasColumnType(LineStringColumnType);
        builder.Ignore(r => r.IsDraft);

        builder.HasAlternateKey(r => new { r.TenantId, r.Id });
        builder.HasIndex(r => new { r.LineId, r.Direction }, DraftPerLineDirectionIndex)
            .HasDatabaseName(DraftPerLineDirectionIndex)
            .IsUnique()
            .HasFilter($"status = '{nameof(RouteStatus.Draft)}'");
        builder.HasIndex(r => new { r.LineId, r.Direction }, PublishedPerLineDirectionIndex)
            .HasDatabaseName(PublishedPerLineDirectionIndex)
            .IsUnique()
            .HasFilter($"status = '{nameof(RouteStatus.Published)}'");
        builder.HasIndex(r => new { r.LineId, r.Direction, r.Version }).HasDatabaseName(VersionIndex).IsUnique();
        builder.HasIndex(r => r.Geometry).HasDatabaseName(GeometryIndex).HasMethod("gist");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(r => r.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Line>()
            .WithMany()
            .HasForeignKey(r => new { r.TenantId, r.LineId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.PublishedBy)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(r => r.Landmarks)
            .WithOne()
            .HasForeignKey(l => new { l.TenantId, l.RouteId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Landmarks).HasField("_landmarks").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RouteLandmarkConfiguration : IEntityTypeConfiguration<RouteLandmark>
{
    public const string Table = "route_landmarks";

    public void Configure(EntityTypeBuilder<RouteLandmark> builder)
    {
        builder.ToTable(Table, t => t.HasCheckConstraint("ck_route_landmarks_progress_m", "progress_m >= 0"));
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Name).HasMaxLength(RouteLandmark.NameMaxLength);
        builder.Property(l => l.Geometry).HasColumnName("geom").HasColumnType("geometry(Point,4326)");
        builder.HasIndex(l => new { l.RouteId, l.ProgressM });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(l => l.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
