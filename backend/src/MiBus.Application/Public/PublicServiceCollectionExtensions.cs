using Microsoft.Extensions.DependencyInjection;

namespace MiBus.Application.Public;

public static class PublicServiceCollectionExtensions
{
    public static IServiceCollection AddPublicInformation(this IServiceCollection services)
    {
        services.AddScoped<PublicLineService>();
        return services;
    }
}
