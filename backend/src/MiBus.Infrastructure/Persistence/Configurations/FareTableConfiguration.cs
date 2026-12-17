using MiBus.Application.Persistence;
using MiBus.Domain.Fares;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class FareTableConfiguration : IEntityTypeConfiguration<FareTable>
{
    public const string Table = "fare_tables";
    public const string DraftPerLineIndex = "ix_fare_tables_line_id_draft";
    public const string VersionIndex = "ix_fare_tables_line_id_version";
    public const string PublishedEffectiveFromIndex = "ix_fare_tables_line_id_effective_from_published";

    public void Configure(EntityTypeBuilder<FareTable> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_fare_tables_version", "version >= 1");
            t.HasCheckConstraint(
                "ck_fare_tables_published_at",
                $"(status = '{nameof(FareTableStatus.Draft)}') = (published_at IS NULL)");
            t.HasCheckConstraint(
                "ck_fare_tables_effective_from",
                $"status = '{nameof(FareTableStatus.Draft)}' OR effective_from IS NOT NULL");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasTextEnum(t => t.Status, "status").IsConcurrencyToken();
        builder.Property<uint>(ConcurrencyToken.RowVersionProperty)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();
        builder.Ignore(t => t.IsDraft);

        builder.HasAlternateKey(t => new { t.TenantId, t.Id });
        builder.HasIndex(t => t.LineId, DraftPerLineIndex)
            .HasDatabaseName(DraftPerLineIndex)
            .IsUnique()
            .HasFilter($"status = '{nameof(FareTableStatus.Draft)}'");
        builder.HasIndex(t => new { t.LineId, t.Version }).HasDatabaseName(VersionIndex).IsUnique();
        builder.HasIndex(t => new { t.LineId, t.EffectiveFrom }, PublishedEffectiveFromIndex)
            .HasDatabaseName(PublishedEffectiveFromIndex)
            .HasFilter($"status = '{nameof(FareTableStatus.Published)}'");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(t => t.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Line>()
            .WithMany()
            .HasForeignKey(t => new { t.TenantId, t.LineId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(t => t.PublishedBy)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.Categories)
            .WithOne()
            .HasForeignKey(c => new { c.TenantId, c.FareTableId })
            .HasPrincipalKey(t => new { t.TenantId, t.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Categories).HasField("_categories").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(t => t.Rules)
            .WithOne()
            .HasForeignKey(r => new { r.TenantId, r.FareTableId })
            .HasPrincipalKey(t => new { t.TenantId, t.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Rules).HasField("_rules").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class FareCategoryConfiguration : IEntityTypeConfiguration<FareCategory>
{
    public const string Table = "fare_categories";

    public void Configure(EntityTypeBuilder<FareCategory> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_fare_categories_discount_percent", "discount_percent BETWEEN 1 AND 100");
            t.HasCheckConstraint(
                "ck_fare_categories_fixed_amount",
                $"calculation = '{nameof(FareCalculation.DiscountPercent)}' OR discount_percent IS NULL");
            t.HasCheckConstraint(
                "ck_fare_categories_general",
                $"category <> '{nameof(PassengerCategory.General)}' OR calculation = '{nameof(FareCalculation.FixedAmount)}'");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasTextEnum(c => c.Category, "category");
        builder.HasTextEnum(c => c.Calculation, "calculation");
        builder.Ignore(c => c.IsDiscount);
        builder.HasIndex(c => new { c.FareTableId, c.Category }).IsUnique();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(c => c.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FareRuleConfiguration : IEntityTypeConfiguration<FareRule>
{
    public const string Table = "fare_rules";
    public const string SegmentCategoryIndex = "ix_fare_rules_segment_category";

    public void Configure(EntityTypeBuilder<FareRule> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_fare_rules_amount_cents", "amount_cents >= 0");
            t.HasCheckConstraint("ck_fare_rules_symmetric", "origin_zone_id <= destination_zone_id");
            t.HasCheckConstraint(
                "ck_fare_rules_zone_names",
                "(origin_zone_name IS NULL) = (destination_zone_name IS NULL)");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.OriginZoneName).HasMaxLength(Zone.NameMaxLength);
        builder.Property(r => r.DestinationZoneName).HasMaxLength(Zone.NameMaxLength);
        builder.HasTextEnum(r => r.Category, "category");
        builder.Ignore(r => r.Segment);
        builder.HasIndex(r => new { r.FareTableId, r.OriginZoneId, r.DestinationZoneId, r.Category })
            .HasDatabaseName(SegmentCategoryIndex)
            .IsUnique();
        builder.HasIndex(r => r.OriginZoneId);
        builder.HasIndex(r => r.DestinationZoneId);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(r => r.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Zone>()
            .WithMany()
            .HasForeignKey(r => new { r.TenantId, r.OriginZoneId })
            .HasPrincipalKey(z => new { z.TenantId, z.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Zone>()
            .WithMany()
            .HasForeignKey(r => new { r.TenantId, r.DestinationZoneId })
            .HasPrincipalKey(z => new { z.TenantId, z.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
