using MiBus.Application.Fleet;
using MiBus.Application.Identity.Users;
using MiBus.Application.Organization;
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
        return services;
    }
}
