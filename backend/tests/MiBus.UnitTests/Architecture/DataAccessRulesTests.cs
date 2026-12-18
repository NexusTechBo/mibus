using System.Reflection;
using MiBus.Application.Platform;
using MiBus.Application.Platform.Bootstrap;
using MiBus.Application.Platform.Maintenance;
using MiBus.Application.Public;
using MiBus.Application.Tenancy;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain.Identity;
using MiBus.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MiBus.UnitTests.Architecture;

public sealed class DataAccessRulesTests
{
    private static readonly string[] RawSqlMethods = ["FromSqlRaw", "ExecuteSqlRaw", "ExecuteSqlRawAsync", "SqlQueryRaw"];

    private static readonly string[] AnySqlMethods =
    [
        .. RawSqlMethods,
        "FromSql",
        "FromSqlInterpolated",
        "ExecuteSql",
        "ExecuteSqlAsync",
        "ExecuteSqlInterpolated",
        "ExecuteSqlInterpolatedAsync",
        "SqlQuery",
    ];

    private const string EtaNamespace = "MiBus.Application.Tracking.Eta";
    private const string AlertsNamespace = "MiBus.Application.Alerts";
    private const string ReportsNamespace = "MiBus.Application.Reports";

    private static readonly string[] PlatformNamespaces =
    [
        "MiBus.Application.Platform",
        "MiBus.Application.Identity.Login",
    ];

    private static readonly string[] PlatformInfrastructureTypes =
    [
        typeof(PlatformDbContext).FullName!,
        typeof(PlatformRowLocks).FullName!,
        typeof(PersistenceServiceCollectionExtensions).FullName!,
    ];

    private static readonly string[] BootstrapNamespaces = ["MiBus.Application.Platform.Bootstrap"];

    private static readonly string[] BootstrapInfrastructureTypes =
    [
        typeof(PlatformBootstrapDbContext).FullName!,
        typeof(PlatformBootstrapServiceCollectionExtensions).FullName!,
    ];

    private static readonly string[] PublicNamespaces = ["MiBus.Application.Public"];

    private static readonly string[] PublicInfrastructureTypes =
    [
        typeof(PublicDbContext).FullName!,
        typeof(PersistenceServiceCollectionExtensions).FullName!,
    ];

    private static readonly string[] InterceptorNamespaces = ["MiBus.Infrastructure.Persistence.Interceptors"];

    private static readonly string[] ShiftCacheNamespaces = ["MiBus.Application.Tracking"];

    private static readonly string[] TenantOverrideNamespaces =
    [
        "MiBus.Application.Tracking.Ingestion",
        "MiBus.Worker",
    ];

    private static Assembly Api => Assembly.Load("MiBus.Api");

    private static Assembly Worker => Assembly.Load("MiBus.Worker");

    private static Assembly ApplicationLayer => typeof(IPlatformDbContext).Assembly;

    private static Assembly Infrastructure => typeof(MiBusDbContext).Assembly;

    [Fact]
    public void ApiWorkerAndApplication_DoNotUseRawSqlMethods()
    {
        var offending = FindRawSql([Api, Worker, ApplicationLayer], allowedNamespaces: []);

        Assert.Empty(offending);
    }

    [Fact]
    public void ApiWorkerAndApplication_DoNotWriteSqlAtAll()
    {
        var offending = FindCallers(TypesIn(Api, Worker, ApplicationLayer), IsAnySql, _ => false);

        Assert.Empty(offending);
    }

    [Fact]
    public void PlatformMaintenance_IsAllowedToUseThePlatformContext()
    {
        Assert.Empty(FindPlatformUsers([typeof(PlatformMaintenanceService)]));
        Assert.NotEmpty(FindUsers([typeof(PlatformMaintenanceService)], IsPlatformType, [], []));
    }

    [Fact]
    public void Eta_DoesNotUseThePublicContextNorTheTenantOverride()
    {
        var eta = TypesIn(ApplicationLayer).Where(type => IsInNamespace(IlInspector.OwnerOf(type), [EtaNamespace])).ToList();

        Assert.NotEmpty(eta);
        Assert.Empty(FindUsers(eta, IsPublicType, [], []));
        Assert.Empty(FindUsers(eta, type => type == typeof(ITenantContextOverride), [], []));
        Assert.Empty(FindCallers(eta, IsTenantOverride, _ => false));
    }

    [Fact]
    public void Alerts_DoNotUseThePublicContextNorTheTenantOverride()
    {
        var alerts = TypesIn(ApplicationLayer).Where(type => IsInNamespace(IlInspector.OwnerOf(type), [AlertsNamespace])).ToList();

        Assert.NotEmpty(alerts);
        Assert.Empty(FindUsers(alerts, IsPublicType, [], []));
        Assert.Empty(FindUsers(alerts, type => type == typeof(ITenantContextOverride), [], []));
        Assert.Empty(FindCallers(alerts, IsTenantOverride, _ => false));
    }

    [Fact]
    public void Reports_DoNotUseThePublicContextNorTheTenantOverride()
    {
        var reports = TypesIn(ApplicationLayer).Where(type => IsInNamespace(IlInspector.OwnerOf(type), [ReportsNamespace])).ToList();

        Assert.NotEmpty(reports);
        Assert.Empty(FindUsers(reports, IsPublicType, [], []));
        Assert.Empty(FindUsers(reports, type => type == typeof(ITenantContextOverride), [], []));
        Assert.Empty(FindCallers(reports, IsTenantOverride, _ => false));
    }

    [Fact]
    public void Infrastructure_UsesOnlyParameterizedSqlOutsideTheInterceptors()
    {
        var offending = FindRawSql([Infrastructure], InterceptorNamespaces);

        Assert.Empty(offending);
    }

    [Fact]
    public void IgnoreQueryFilters_IsOnlyUsedByPlatformCode()
    {
        var offending = FindCallers(
            TypesIn(Api, Worker, ApplicationLayer, Infrastructure),
            IsIgnoreQueryFilters,
            type => IsInNamespace(type, PlatformNamespaces));

        Assert.Empty(offending);
    }

    [Fact]
    public void PlatformDbContext_IsOnlyUsedByPlatformAndLoginFeatures()
    {
        var offending = FindPlatformUsers(TypesIn(Api, Worker, ApplicationLayer, Infrastructure));

        Assert.Empty(offending);
    }

    [Fact]
    public void PlatformBootstrapDbContext_IsOnlyUsedByThePlatformAdminBootstrap()
    {
        var offending = FindUsers(
            TypesIn(Api, Worker, ApplicationLayer, Infrastructure),
            IsBootstrapType,
            BootstrapNamespaces,
            BootstrapInfrastructureTypes);

        Assert.Empty(offending);
    }

    [Fact]
    public void PublicDbContext_IsOnlyUsedByThePublicFeature()
    {
        var offending = FindPublicUsers(TypesIn(Api, Worker, ApplicationLayer, Infrastructure));

        Assert.Empty(offending);
    }

    [Fact]
    public void TenantContextOverride_IsOnlyUsedByIngestionAndWorkerJobs()
    {
        var offending = FindCallers(
            TypesIn(Api, Worker, ApplicationLayer, Infrastructure),
            IsTenantOverride,
            type => IsInNamespace(type, TenantOverrideNamespaces));

        Assert.Empty(offending);
    }

    [Fact]
    public void ActiveShiftCacheInvalidation_IsOnlyCalledFromTracking()
    {
        var offending = FindCallers(
            TypesIn(Api, Worker, ApplicationLayer, Infrastructure),
            IsShiftCacheInvalidation,
            type => IsInNamespace(type, ShiftCacheNamespaces));

        Assert.Empty(offending);
    }

    [Fact]
    public void Inspector_DetectsForbiddenUsages()
    {
        Assert.NotEmpty(FindCallers([typeof(ShiftCacheSample)], IsShiftCacheInvalidation, _ => false));
        Assert.NotEmpty(FindCallers([typeof(TenantOverrideSample)], IsTenantOverride, _ => false));
        Assert.Empty(FindCallers([typeof(RawSqlSample)], IsTenantOverride, _ => false));
        Assert.NotEmpty(FindRawSqlIn([typeof(RawSqlSample)], allowedNamespaces: []));
        Assert.NotEmpty(FindCallers([typeof(InterpolatedSqlSample)], IsAnySql, _ => false));
        Assert.Empty(FindCallers([typeof(InterpolatedSqlSample)], IsRawSql, _ => false));
        Assert.NotEmpty(FindCallers([typeof(IgnoreFiltersSample)], IsIgnoreQueryFilters, _ => false));
        Assert.NotEmpty(FindPlatformUsers([typeof(ConstructorSample)]));
        Assert.NotEmpty(FindPlatformUsers(NestedTypes(typeof(LambdaSample))));
        Assert.NotEmpty(FindPlatformUsers([typeof(DirectContextSample)]));
        Assert.Empty(FindPlatformUsers([typeof(RawSqlSample), typeof(IgnoreFiltersSample)]));
        Assert.NotEmpty(FindPublicUsers([typeof(PublicSample)]));
        Assert.NotEmpty(FindPublicUsers([typeof(PublicFactorySample)]));
        Assert.Empty(FindPublicUsers([typeof(ConstructorSample)]));
    }

    private static List<string> FindRawSql(Assembly[] assemblies, string[] allowedNamespaces) =>
        FindRawSqlIn(TypesIn(assemblies), allowedNamespaces);

    private static List<string> FindRawSqlIn(IEnumerable<Type> types, string[] allowedNamespaces) =>
        FindCallers(types, IsRawSql, type => IsInNamespace(type, allowedNamespaces));

    private static List<string> FindPlatformUsers(IEnumerable<Type> types) =>
        FindUsers(types, IsPlatformType, PlatformNamespaces, PlatformInfrastructureTypes);

    private static List<string> FindPublicUsers(IEnumerable<Type> types) =>
        FindUsers(types, IsPublicType, PublicNamespaces, PublicInfrastructureTypes);

    private static List<string> FindUsers(
        IEnumerable<Type> types,
        Func<Type, bool> isRestricted,
        string[] allowedNamespaces,
        string[] allowedInfrastructureTypes)
    {
        var offending = new List<string>();
        foreach (var type in types)
        {
            var owner = IlInspector.OwnerOf(type);
            if (IsInNamespace(owner, allowedNamespaces) || allowedInfrastructureTypes.Contains(owner.FullName))
            {
                continue;
            }

            var usesInSignatures =
                type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                    .Any(field => IlInspector.Mentions(field.FieldType, isRestricted))
                || IlInspector.MethodsOf(type).Any(method =>
                    IlInspector.Mentions(method, isRestricted)
                    || IlInspector.ReferencedMembers(method).Any(member => IlInspector.Mentions(member, isRestricted)));

            if (usesInSignatures)
            {
                offending.Add(type.FullName ?? type.Name);
            }
        }

        return offending;
    }

    private static List<string> FindCallers(IEnumerable<Type> types, Func<MethodBase, bool> isForbidden, Func<Type, bool> isAllowed) =>
        [.. types
            .Where(type => !isAllowed(IlInspector.OwnerOf(type)))
            .SelectMany(type => IlInspector.MethodsOf(type)
                .SelectMany(method => IlInspector.ReferencedMembers(method)
                    .OfType<MethodBase>()
                    .Where(isForbidden)
                    .Select(called => $"{type.FullName}.{method.Name} -> {called.Name}")))];

    private static bool IsRawSql(MethodBase method) =>
        RawSqlMethods.Contains(method.Name, StringComparer.Ordinal) && IsEntityFramework(method);

    private static bool IsAnySql(MethodBase method) =>
        AnySqlMethods.Contains(method.Name, StringComparer.Ordinal) && IsEntityFramework(method);

    private static bool IsIgnoreQueryFilters(MethodBase method) =>
        method.Name == nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters) && IsEntityFramework(method);

    private static bool IsTenantOverride(MethodBase method) =>
        method.Name == nameof(ITenantContextOverride.Override)
        && method.DeclaringType is { } declaring
        && typeof(ITenantContextOverride).IsAssignableFrom(declaring);

    private static bool IsShiftCacheInvalidation(MethodBase method) =>
        method.Name == nameof(IActiveShiftCache.Invalidate)
        && method.DeclaringType is { } declaring
        && typeof(IActiveShiftCache).IsAssignableFrom(declaring);

    private static bool IsEntityFramework(MethodBase method) =>
        method.DeclaringType?.Namespace?.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) == true;

    private static bool IsPlatformType(Type type) =>
        type == typeof(IPlatformDbContext)
        || type == typeof(PlatformDbContext)
        || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDbContextFactory<>)
            && type.GetGenericArguments()[0] == typeof(PlatformDbContext));

    private static bool IsPublicType(Type type) =>
        type == typeof(IPublicDbContext)
        || type == typeof(PublicDbContext)
        || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDbContextFactory<>)
            && type.GetGenericArguments()[0] == typeof(PublicDbContext));

    private static bool IsBootstrapType(Type type) =>
        type == typeof(IPlatformBootstrapDbContext) || type == typeof(PlatformBootstrapDbContext);

    private static bool IsInNamespace(Type type, string[] namespaces) =>
        namespaces.Any(allowed => type.Namespace == allowed
            || (type.Namespace?.StartsWith(allowed + ".", StringComparison.Ordinal) ?? false));

    private static IEnumerable<Type> TypesIn(params Assembly[] assemblies) =>
        assemblies.SelectMany(IlInspector.TypesOf);

    private static Type[] NestedTypes(Type type) =>
        [type, .. type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)];

    private sealed class RawSqlSample
    {
        public static int Run(MiBusDbContext db) => db.Database.ExecuteSqlRaw("SELECT 1");
    }

    private sealed class InterpolatedSqlSample
    {
        public static IQueryable<int> Run(MiBusDbContext db, int value) => db.Database.SqlQuery<int>($"SELECT {value}");
    }

    private sealed class IgnoreFiltersSample
    {
        public static IQueryable<User> Run(MiBusDbContext db) => db.Users.IgnoreQueryFilters();
    }

    private sealed class ConstructorSample(IDbContextFactory<PlatformDbContext> factory)
    {
        public override string ToString() => factory.ToString() ?? string.Empty;
    }

    private sealed class LambdaSample
    {
        public static Delegate Endpoint() => (IPlatformDbContext platform) => platform.Users.Count();
    }

    private sealed class TenantOverrideSample
    {
        public static void Run(ITenantContextOverride tenant, Guid tenantId)
        {
            using var scope = tenant.Override(tenantId);
        }
    }

    private sealed class ShiftCacheSample
    {
        public static void Run(IActiveShiftCache cache, Guid driverId) => cache.Invalidate(driverId);
    }

    private sealed class PublicSample
    {
        public static int Count(IPublicDbContext db) => db.Lines.Count();
    }

    private sealed class PublicFactorySample(IDbContextFactory<PublicDbContext> factory)
    {
        public override string ToString() => factory.ToString() ?? string.Empty;
    }

    private sealed class DirectContextSample
    {
        public static int Count(IServiceProvider services) =>
            ((PlatformDbContext)services.GetService(typeof(PlatformDbContext))!).Users.Count();
    }
}
