using MiBus.Application.Tenancy;
using MiBus.Infrastructure.Persistence;

namespace MiBus.Api.Tenancy;

internal static class TenancyServiceCollectionExtensions
{
    public static IServiceCollection AddTenancyAndPersistence(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<HttpTenantContext>();
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<HttpTenantContext>());
        services.AddScoped<ITenantContextOverride>(provider => provider.GetRequiredService<HttpTenantContext>());
        services.AddMiBusPersistence();
        return services;
    }
}
