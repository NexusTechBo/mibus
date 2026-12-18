using MiBus.Application.Persistence;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Routes;
using MiBus.Domain.Shifts;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public const string Table = "shifts";
    public const string ActiveBusIndex = "ix_shifts_bus_id_active";
    public const string ActiveDriverIndex = "ix_shifts_driver_id_active";
    public const string RowVersion = ConcurrencyToken.Property;

    private const string IsActive = $"status = '{nameof(ShiftStatus.Active)}'";

    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_shifts_ended_at", $"(ended_at IS NULL) = ({IsActive})");
            t.HasCheckConstraint("ck_shifts_period", "ended_at IS NULL OR ended_at >= started_at");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasTextEnum(s => s.Status, "status");
        builder.Property<uint>(RowVersion).IsRowVersion();
        builder.Property(s => s.CloseNote).HasMaxLength(Shift.CloseNoteMaxLength);
        builder.Ignore(s => s.IsActive);
        builder.Ignore(s => s.CurrentTrip);

        builder.HasAlternateKey(s => new { s.TenantId, s.Id });
        builder.HasIndex(s => s.BusId, ActiveBusIndex)
            .HasDatabaseName(ActiveBusIndex)
            .IsUnique()
            .HasFilter(IsActive);
        builder.HasIndex(s => s.DriverId, ActiveDriverIndex)
            .HasDatabaseName(ActiveDriverIndex)
            .IsUnique()
            .HasFilter(IsActive);
        builder.HasIndex(s => new { s.DriverId, s.StartedAt });
        builder.HasIndex(s => new { s.TenantId, s.StartedAt });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Line>()
            .WithMany()
            .HasForeignKey(s => new { s.TenantId, s.LineId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Bus>()
            .WithMany()
            .HasForeignKey(s => new { s.TenantId, s.BusId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Driver>()
            .WithMany()
            .HasForeignKey(s => new { s.TenantId, s.DriverId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.StartedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.ClosedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Trips)
            .WithOne()
            .HasForeignKey(t => new { t.TenantId, t.ShiftId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(s => s.Trips).HasField("_trips").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TripConfiguration : IEntityTypeConfiguration<Trip>
{
    public const string Table = "trips";
    public const string OpenTripIndex = "ix_trips_shift_id_open";
    public const string SequenceIndex = "ix_trips_shift_id_sequence";
    public const string PendingMetricsIndex = "ix_trips_pending_metrics";
    public const string TenantStartedAtIndex = "ix_trips_tenant_id_started_at";
    public const string TenantRouteStartedAtIndex = "ix_trips_tenant_id_route_id_started_at";

    public void Configure(EntityTypeBuilder<Trip> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_trips_sequence", "sequence >= 1");
            t.HasCheckConstraint("ck_trips_period", "ended_at IS NULL OR ended_at >= started_at");
            t.HasCheckConstraint("ck_trips_distance_m", "distance_m IS NULL OR distance_m >= 0");
            t.HasCheckConstraint("ck_trips_covered_m", "covered_m IS NULL OR covered_m >= 0");
            t.HasCheckConstraint(
                "ck_trips_measured",
                "measured_at IS NULL OR (ended_at IS NOT NULL AND distance_m IS NOT NULL AND (covered_m IS NULL) = (completed IS NULL))");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasTextEnum(t => t.Direction, "direction");
        builder.Ignore(t => t.IsOpen);

        builder.HasIndex(t => new { t.ShiftId, t.Sequence }).HasDatabaseName(SequenceIndex).IsUnique();
        builder.HasIndex(t => t.ShiftId, OpenTripIndex)
            .HasDatabaseName(OpenTripIndex)
            .IsUnique()
            .HasFilter("ended_at IS NULL");
        builder.HasIndex(t => new { t.TenantId, t.EndedAt }, PendingMetricsIndex)
            .HasDatabaseName(PendingMetricsIndex)
            .HasFilter("measured_at IS NULL AND ended_at IS NOT NULL");
        builder.HasIndex(t => new { t.TenantId, t.StartedAt }, TenantStartedAtIndex)
            .HasDatabaseName(TenantStartedAtIndex);
        builder.HasIndex(t => new { t.TenantId, t.RouteId, t.StartedAt }, TenantRouteStartedAtIndex)
            .HasDatabaseName(TenantRouteStartedAtIndex);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(t => t.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Route>()
            .WithMany()
            .HasForeignKey(t => new { t.TenantId, t.RouteId })
            .HasPrincipalKey(r => new { r.TenantId, r.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OccupancyReportConfiguration : IEntityTypeConfiguration<OccupancyReport>
{
    public const string Table = "occupancy_reports";

    public void Configure(EntityTypeBuilder<OccupancyReport> builder)
    {
        builder.ToTable(Table);
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.HasTextEnum(o => o.Level, "level");

        builder.HasIndex(o => new { o.ShiftId, o.ReportedAt })
            .HasDatabaseName("ix_occupancy_reports_shift_id_reported_at")
            .IsDescending(false, true);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(o => o.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Shift>()
            .WithMany()
            .HasForeignKey(o => new { o.TenantId, o.ShiftId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
