using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Application.Identity.Login;

public static class IdentityLoginServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityLogin(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new LoginPolicyOptions());
        services.AddScoped<AuthAudit>();
        services.AddScoped<RefreshTokenService>();
        services.AddScoped<LoginAttempts>();
        services.AddScoped<PanelAccounts>();
        services.AddScoped<PanelLoginService>();
        services.AddScoped<PanelSessionService>();
        services.AddScoped<DriverLoginService>();
        return services;
    }
}
