using MiBus.Application.Tenancy;
using MiBus.Infrastructure.Persistence;

namespace MiBus.Api.Tenancy;

internal static class TenancyServiceCollectionExtensions
{
    public static IServiceCollection AddTenancyAndPersistence(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ITenantContext, HttpTenantContext>();
        services.AddMiBusPersistence();
        return services;
    }
}
