using System.Linq.Expressions;
using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Domain.Alerts;
using MiBus.Domain.Auditing;
using MiBus.Domain.Common;
using MiBus.Domain.Fares;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Routes;
using MiBus.Domain.Shifts;
using MiBus.Domain.Tenancy;
using MiBus.Domain.Zones;
using MiBus.Infrastructure.Persistence.Configurations;
using MiBus.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Infrastructure.Persistence;

public sealed class MiBusDbContext(DbContextOptions<MiBusDbContext> options, ITenantContext tenantContext)
    : DbContext(options), IAppDbContext, ITenantBoundContext
{
    public const string TenantFilter = "Tenant";

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Line> Lines => Set<Line>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Owner> Owners => Set<Owner>();

    public DbSet<Bus> Buses => Set<Bus>();

    public DbSet<Driver> Drivers => Set<Driver>();

    public DbSet<Route> Routes => Set<Route>();

    public DbSet<RouteLandmark> RouteLandmarks => Set<RouteLandmark>();

    public DbSet<Zone> Zones => Set<Zone>();

    public DbSet<FareTable> FareTables => Set<FareTable>();

    public DbSet<FareCategory> FareCategories => Set<FareCategory>();

    public DbSet<FareRule> FareRules => Set<FareRule>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<Trip> Trips => Set<Trip>();

    public DbSet<OccupancyReport> OccupancyReports => Set<OccupancyReport>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<AlertSettings> AlertSettings => Set<AlertSettings>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public Guid? CurrentTenantId => tenantContext.IsResolved ? tenantContext.TenantId : null;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(TenantConnectionInterceptor.Instance, TenantSaveChangesInterceptor.Instance);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("postgis");
        modelBuilder.ApplyConfiguration(new TenantConfiguration());
        modelBuilder.ApplyConfiguration(new LineConfiguration());
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new OwnerConfiguration());
        modelBuilder.ApplyConfiguration(new BusConfiguration());
        modelBuilder.ApplyConfiguration(new DriverConfiguration());
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
        modelBuilder.ApplyConfiguration(new RefreshTokenConfiguration());
        modelBuilder.ApplyConfiguration(new UserRecoveryCodeConfiguration());
        modelBuilder.ApplyConfiguration(new RouteConfiguration());
        modelBuilder.ApplyConfiguration(new RouteLandmarkConfiguration());
        modelBuilder.ApplyConfiguration(new ZoneConfiguration());
        modelBuilder.ApplyConfiguration(new FareTableConfiguration());
        modelBuilder.ApplyConfiguration(new FareCategoryConfiguration());
        modelBuilder.ApplyConfiguration(new FareRuleConfiguration());
        modelBuilder.ApplyConfiguration(new ShiftConfiguration());
        modelBuilder.ApplyConfiguration(new TripConfiguration());
        modelBuilder.ApplyConfiguration(new OccupancyReportConfiguration());
        modelBuilder.ApplyConfiguration(new AlertConfiguration());
        modelBuilder.ApplyConfiguration(new AlertSettingsConfiguration());

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            var clrType = entityType.ClrType;
            if (typeof(ITenantOwned).IsAssignableFrom(clrType) || typeof(ITenantScoped).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasQueryFilter(TenantFilter, BuildTenantFilter(clrType));
            }
        }

        modelBuilder.Entity<Tenant>().HasQueryFilter(TenantFilter, t => t.Id == CurrentTenantId);
    }

    private LambdaExpression BuildTenantFilter(Type clrType)
    {
        var entity = Expression.Parameter(clrType, "e");
        Expression tenantId = Expression.Property(entity, nameof(ITenantOwned.TenantId));
        if (tenantId.Type != typeof(Guid?))
        {
            tenantId = Expression.Convert(tenantId, typeof(Guid?));
        }

        var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
        return Expression.Lambda(Expression.Equal(tenantId, current), entity);
    }
}
