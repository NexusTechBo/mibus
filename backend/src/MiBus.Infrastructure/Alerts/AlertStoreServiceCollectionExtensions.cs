using MiBus.Application.Alerts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Infrastructure.Alerts;

public static class AlertStoreServiceCollectionExtensions
{
    public static IServiceCollection AddAlertStore(this IServiceCollection services)
    {
        services.TryAddScoped<IAlertStore, AlertStore>();
        return services;
    }
}
