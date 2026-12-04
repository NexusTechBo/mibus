using MiBus.Application.Fares;
using MiBus.Application.Fleet;
using MiBus.Application.Identity.Users;
using MiBus.Application.Organization;
using MiBus.Application.Routes;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Zones;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Application;

public static class AdministrationServiceCollectionExtensions
{
    public static IServiceCollection AddCentralAdministration(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<LineService>();
        services.AddScoped<OwnerService>();
        services.AddScoped<BusService>();
        services.AddScoped<DriverService>();
        services.AddScoped<TenantUserService>();
        services.AddSingleton<RoutePlanner>();
        services.AddSingleton<RouteWarnings>();
        services.AddScoped<RouteService>();
        services.AddSingleton<ZonePlanner>();
        services.AddScoped<ZoneService>();
        services.AddScoped<FareService>();
        services.TryAddSingleton<ActiveShiftCache>();
        services.TryAddSingleton<IActiveShiftCache>(provider => provider.GetRequiredService<ActiveShiftCache>());
        services.AddScoped<ShiftStarter>();
        services.AddScoped<ShiftClosures>();
        services.AddScoped<ShiftAdministrationService>();
        services.AddScoped<DriverShiftService>();
        return services;
    }
}
