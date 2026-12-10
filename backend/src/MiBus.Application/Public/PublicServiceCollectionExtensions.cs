using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Application.Public;

public static class PublicServiceCollectionExtensions
{
    public static IServiceCollection AddPublicInformation(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PublicFareService>();
        services.AddScoped<PublicLineService>();
        services.AddSingleton<IPublicLineDirectory, PublicLineDirectory>();
        services.AddScoped<PublicLiveBusService>();
        services.TryAddSingleton<IValidator<PublicArrivalsQuery>, PublicArrivalsQueryValidator>();
        services.AddScoped<PublicArrivalsService>();
        return services;
    }
}
