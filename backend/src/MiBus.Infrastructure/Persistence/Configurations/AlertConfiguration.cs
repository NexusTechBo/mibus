using MiBus.Application.Persistence;
using MiBus.Domain.Alerts;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Shifts;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal sealed class AlertConfiguration : IEntityTypeConfiguration<Alert>
{
    public const string Table = "alerts";
    public const string OpenPerShiftIndex = "ix_alerts_shift_id_type_open";
    public const string OpenedAtIndex = "ix_alerts_tenant_id_opened_at";
    public const string OpenPerLineIndex = "ix_alerts_tenant_id_line_id_open";
    public const string BusIndex = "ix_alerts_tenant_id_bus_id_opened_at";
    public const string PointColumnType = "geometry(Point,4326)";
    public const string IsOpen = "closed_at IS NULL";

    public static readonly string[] AppUpdatableColumns =
    [
        "closed_at",
        "close_reason",
        "peak_off_route_m",
        "acknowledged_by_user_id",
        "acknowledged_at",
        "note",
        "updated_at",
    ];

    public void Configure(EntityTypeBuilder<Alert> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_alerts_closed", "(closed_at IS NULL) = (close_reason IS NULL)");
            t.HasCheckConstraint("ck_alerts_period", "closed_at IS NULL OR closed_at >= opened_at");
            t.HasCheckConstraint("ck_alerts_started_at", "started_at <= opened_at");
            t.HasCheckConstraint("ck_alerts_acknowledged", "(acknowledged_at IS NULL) = (acknowledged_by_user_id IS NULL)");
            t.HasCheckConstraint("ck_alerts_note", $"note IS NULL OR char_length(note) <= {Alert.NoteMaxLength}");
            t.HasCheckConstraint("ck_alerts_peak_off_route_m", "peak_off_route_m IS NULL OR peak_off_route_m >= 0");
            t.HasCheckConstraint("ck_alerts_stopped_progress_m", "stopped_progress_m IS NULL OR stopped_progress_m >= 0");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasTextEnum(a => a.Type, "type");
        builder.HasNullableTextEnum(a => a.Direction, "direction");
        builder.HasNullableTextEnum(a => a.CloseReason, "close_reason");
        builder.Property(a => a.LandmarkName).HasMaxLength(Alert.LandmarkNameMaxLength);
        builder.Property(a => a.Note).HasMaxLength(Alert.NoteMaxLength);
        builder.Property(a => a.Location).HasColumnName("geom").HasColumnType(PointColumnType);
        builder.Ignore(a => a.Status);

        builder.HasIndex(a => new { a.ShiftId, a.Type }, OpenPerShiftIndex)
            .HasDatabaseName(OpenPerShiftIndex)
            .IsUnique()
            .HasFilter(IsOpen);
        builder.HasIndex(a => new { a.TenantId, a.OpenedAt }, OpenedAtIndex)
            .HasDatabaseName(OpenedAtIndex)
            .IsDescending(false, true);
        builder.HasIndex(a => new { a.TenantId, a.LineId }, OpenPerLineIndex)
            .HasDatabaseName(OpenPerLineIndex)
            .HasFilter(IsOpen);
        builder.HasIndex(a => new { a.TenantId, a.BusId, a.OpenedAt }, BusIndex)
            .HasDatabaseName(BusIndex);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(a => a.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Line>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.LineId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Bus>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.BusId })
            .HasPrincipalKey(b => new { b.TenantId, b.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Driver>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.DriverId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Shift>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.ShiftId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Trip>()
            .WithMany()
            .HasForeignKey(a => new { a.TenantId, a.TripId })
            .HasPrincipalKey(t => new { t.TenantId, t.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.AcknowledgedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AlertSettingsConfiguration : IEntityTypeConfiguration<AlertSettings>
{
    public const string Table = "alert_settings";
    public const string TenantIndex = DatabaseConstraints.AlertSettingsPerTenant;

    public void Configure(EntityTypeBuilder<AlertSettings> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint(
                "ck_alert_settings_off_route_m",
                $"off_route_m BETWEEN {AlertThresholds.MinOffRouteM} AND {AlertThresholds.MaxOffRouteM}");
            t.HasCheckConstraint(
                "ck_alert_settings_off_route_minutes",
                $"off_route_minutes BETWEEN {AlertThresholds.MinOffRouteMinutes} AND {AlertThresholds.MaxOffRouteMinutes}");
            t.HasCheckConstraint(
                "ck_alert_settings_stopped_minutes",
                $"stopped_minutes BETWEEN {AlertThresholds.MinStoppedMinutes} AND {AlertThresholds.MaxStoppedMinutes}");
            t.HasCheckConstraint(
                "ck_alert_settings_terminal_radius_m",
                $"terminal_radius_m BETWEEN {AlertThresholds.MinTerminalRadiusM} AND {AlertThresholds.MaxTerminalRadiusM}");
            t.HasCheckConstraint(
                "ck_alert_settings_no_signal_minutes",
                $"no_signal_minutes BETWEEN {AlertThresholds.MinNoSignalMinutes} AND {AlertThresholds.MaxNoSignalMinutes}");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property<uint>(ConcurrencyToken.Property).IsRowVersion();
        builder.Ignore(s => s.Thresholds);
        builder.HasIndex(s => s.TenantId, TenantIndex).HasDatabaseName(TenantIndex).IsUnique();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
