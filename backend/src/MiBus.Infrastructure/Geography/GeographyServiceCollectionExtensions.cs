using MiBus.Application.Geography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Infrastructure.Geography;

public static class GeographyServiceCollectionExtensions
{
    public static IServiceCollection AddGeography(this IServiceCollection services)
    {
        services.AddOptions<ServiceAreaOptions>()
            .BindConfiguration(ServiceAreaOptions.Section)
            .Validate(area => area.IsValid, $"{ServiceAreaOptions.Section} debe definir un rectángulo válido (mínimos menores que máximos).")
            .ValidateOnStart();
        services.TryAddSingleton<IRouteGeometryCalculator, ProjNetRouteGeometryCalculator>();
        services.TryAddSingleton<IZoneGeometryCalculator, ProjNetZoneGeometryCalculator>();
        return services;
    }
}
