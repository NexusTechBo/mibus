using FluentValidation;
using MiBus.Application.Alerts;
using MiBus.Application.Fares;
using MiBus.Application.Fleet;
using MiBus.Application.Identity.Users;
using MiBus.Application.Organization;
using MiBus.Application.Reports;
using MiBus.Application.Routes;
using MiBus.Application.Shifts;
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
        services.AddScoped<ShiftStarter>();
        services.AddScoped<ShiftClosures>();
        services.AddScoped<ShiftAdministrationService>();
        services.TryAddSingleton<IValidator<ShiftTrackQuery>, ShiftTrackQueryValidator>();
        services.AddScoped<ShiftTrackService>();
        services.AddScoped<DriverShiftService>();
        services.TryAddSingleton<IValidator<AlertListQuery>, AlertListQueryValidator>();
        services.AddScoped<AlertService>();
        services.AddScoped<AlertSettingsService>();
        services.TryAddSingleton<IValidator<OperationsReportQuery>, OperationsReportQueryValidator>();
        services.AddScoped<OperationsReportService>();
        services.AddScoped<TodayReportService>();
        return services;
    }
}
