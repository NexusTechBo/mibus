using MiBus.Domain.Alerts;
using MiBus.Domain.Auditing;
using MiBus.Domain.Fares;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Routes;
using MiBus.Domain.Shifts;
using MiBus.Domain.Tenancy;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace MiBus.Application.Persistence;

public interface IAppDbContext : IVersionedDbContext
{
    DbSet<Tenant> Tenants { get; }

    DbSet<Line> Lines { get; }

    DbSet<User> Users { get; }

    DbSet<Owner> Owners { get; }

    DbSet<Bus> Buses { get; }

    DbSet<Driver> Drivers { get; }

    DbSet<Route> Routes { get; }

    DbSet<Zone> Zones { get; }

    DbSet<FareTable> FareTables { get; }

    DbSet<Shift> Shifts { get; }

    DbSet<Trip> Trips { get; }

    DbSet<OccupancyReport> OccupancyReports { get; }

    DbSet<Alert> Alerts { get; }

    DbSet<AlertSettings> AlertSettings { get; }

    DbSet<AuditLog> AuditLogs { get; }

    DatabaseFacade Database { get; }
}
