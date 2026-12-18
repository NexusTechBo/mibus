using MiBus.Application.Reports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Infrastructure.Reports;

public static class ReportsServiceCollectionExtensions
{
    public static IServiceCollection AddOperationsReports(this IServiceCollection services)
    {
        services.TryAddScoped<IOperationsReportQueries, OperationsReportQueries>();
        services.TryAddSingleton<IXlsxReportWriter, XlsxReportWriter>();
        return services;
    }
}
