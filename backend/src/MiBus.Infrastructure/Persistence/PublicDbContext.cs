using MiBus.Application.Public;
using MiBus.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Infrastructure.Persistence;

public sealed class PublicDbContext(DbContextOptions<PublicDbContext> options) : DbContext(options), IPublicDbContext
{
    private const string ReadOnlyMessage = "El acceso público es de solo lectura.";

    public IQueryable<PublicTenantRow> Tenants => Set<PublicTenantRow>().AsNoTracking();

    public IQueryable<PublicLineRow> Lines => Set<PublicLineRow>().AsNoTracking();

    public IQueryable<PublicRouteRow> Routes => Set<PublicRouteRow>().AsNoTracking();

    public IQueryable<PublicLandmarkRow> Landmarks => Set<PublicLandmarkRow>().AsNoTracking();

    public IQueryable<PublicFareTableRow> FareTables => Set<PublicFareTableRow>().AsNoTracking();

    public IQueryable<PublicFareCategoryRow> FareCategories => Set<PublicFareCategoryRow>().AsNoTracking();

    public IQueryable<PublicFareRuleRow> FareRules => Set<PublicFareRuleRow>().AsNoTracking();

    public async Task<IReadOnlyList<NearbyRouteRow>> FindNearbyRoutesAsync(
        double latitude,
        double longitude,
        int radiusM,
        int maxLines,
        IReadOnlyCollection<Guid>? lineIds,
        CancellationToken cancellationToken) =>
        await Set<NearbyRouteRow>()
            .FromSql(lineIds is null
                ? NearbyRoutesQuery(latitude, longitude, radiusM, maxLines)
                : NearbyRoutesOfLinesQuery(latitude, longitude, radiusM, [.. lineIds]))
            .AsNoTracking()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ZoneHitRow>> FindZonesAtAsync(
        double latitude,
        double longitude,
        IReadOnlyCollection<Guid> zoneIds,
        CancellationToken cancellationToken) =>
        zoneIds.Count == 0
            ? []
            : await Set<ZoneHitRow>()
                .FromSql(ZonesAtQuery(latitude, longitude, [.. zoneIds]))
                .AsNoTracking()
                .ToListAsync(cancellationToken);

    internal static FormattableString ZonesAtQuery(double latitude, double longitude, Guid[] zoneIds) => $"""
        SELECT z.id AS zone_id,
               ST_Distance(ST_Boundary(z.geom)::geography, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography) AS depth_m
        FROM zones AS z
        WHERE z.id = ANY ({zoneIds})
          AND ST_Covers(z.geom, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326))
        ORDER BY depth_m DESC, z.id
        """;

    internal static FormattableString NearbyRoutesQuery(double latitude, double longitude, int radiusM, int maxLines) => $"""
        WITH candidate AS (
            SELECT r.line_id,
                   ST_Distance(r.display_geom::geography, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography) AS distance_m
            FROM routes AS r
            WHERE r.status = 'Published'
            ORDER BY r.display_geom::geography <-> ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography
            LIMIT {maxLines * 2}
        ), nearest_line AS (
            SELECT c.line_id
            FROM candidate AS c
            WHERE c.distance_m <= {radiusM}
            GROUP BY c.line_id
            ORDER BY min(c.distance_m), c.line_id
            LIMIT {maxLines}
        )
        SELECT r.line_id,
               r.direction,
               ST_Distance(r.display_geom::geography, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography) AS distance_m
        FROM routes AS r
        WHERE r.status = 'Published'
          AND r.line_id IN (SELECT line_id FROM nearest_line)
          AND ST_DWithin(r.display_geom::geography, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography, {radiusM})
        """;

    internal static FormattableString NearbyRoutesOfLinesQuery(double latitude, double longitude, int radiusM, Guid[] lineIds) => $"""
        SELECT r.line_id,
               r.direction,
               ST_Distance(r.display_geom::geography, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography) AS distance_m
        FROM routes AS r
        WHERE r.status = 'Published'
          AND r.line_id = ANY ({lineIds})
          AND ST_DWithin(r.display_geom::geography, ST_SetSRID(ST_MakePoint({longitude}, {latitude}), 4326)::geography, {radiusM})
        """;

    public override int SaveChanges(bool acceptAllChangesOnSuccess) => throw new InvalidOperationException(ReadOnlyMessage);

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException(ReadOnlyMessage);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PublicTenantRow>(builder =>
        {
            builder.ToTable("tenants");
            builder.HasKey(t => t.Id);
        });

        modelBuilder.Entity<PublicLineRow>(builder =>
        {
            builder.ToTable("lines");
            builder.HasKey(l => l.Id);
        });

        modelBuilder.Entity<PublicRouteRow>(builder =>
        {
            builder.ToTable(RouteConfiguration.Table);
            builder.HasKey(r => r.Id);
            builder.Property(r => r.Direction).HasConversion<string>();
            builder.Property(r => r.Status).HasConversion<string>();
            builder.Property(r => r.DisplayGeometry).HasColumnName("display_geom").HasColumnType(RouteConfiguration.LineStringColumnType);
        });

        modelBuilder.Entity<PublicLandmarkRow>(builder =>
        {
            builder.ToTable(RouteLandmarkConfiguration.Table);
            builder.HasKey(l => l.Id);
            builder.Property(l => l.Geometry).HasColumnName("geom");
        });

        modelBuilder.Entity<PublicFareTableRow>(builder =>
        {
            builder.ToTable(FareTableConfiguration.Table);
            builder.HasKey(t => t.Id);
            builder.Property(t => t.Status).HasConversion<string>();
        });

        modelBuilder.Entity<PublicFareCategoryRow>(builder =>
        {
            builder.ToTable(FareCategoryConfiguration.Table);
            builder.HasKey(c => c.Id);
            builder.Property(c => c.Category).HasConversion<string>();
            builder.Property(c => c.Calculation).HasConversion<string>();
        });

        modelBuilder.Entity<PublicFareRuleRow>(builder =>
        {
            builder.ToTable(FareRuleConfiguration.Table);
            builder.HasKey(r => r.Id);
            builder.Property(r => r.Category).HasConversion<string>();
        });

        modelBuilder.Entity<ZoneHitRow>(builder =>
        {
            builder.HasNoKey();
            builder.ToTable((string?)null);
        });

        modelBuilder.Entity<NearbyRouteRow>(builder =>
        {
            builder.HasNoKey();
            builder.ToTable((string?)null);
            builder.Property(r => r.Direction).HasConversion<string>();
        });
    }

    internal static IReadOnlyDictionary<string, string[]> MappedColumns(PublicDbContext context) =>
        context.Model.GetEntityTypes()
            .Where(entity => entity.GetTableName() is not null)
            .ToDictionary(
                entity => entity.GetTableName()!,
                entity => entity.GetProperties().Select(property => property.GetColumnName()).Order(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
}
