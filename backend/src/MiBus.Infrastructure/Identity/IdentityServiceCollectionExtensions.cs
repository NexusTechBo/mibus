using MiBus.Application.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.Infrastructure.Identity;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddSingleton<ITotpService, OtpNetTotpService>();
        services.AddSingleton<ITotpSecretProtector, AesGcmTotpSecretProtector>();
        return services;
    }
}
