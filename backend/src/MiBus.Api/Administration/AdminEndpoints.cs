using MiBus.Api.Alerts;
using MiBus.Api.Auth;
using MiBus.Api.Fares;
using MiBus.Api.Fleet;
using MiBus.Api.Identity;
using MiBus.Api.Organization;
using MiBus.Api.Platform;
using MiBus.Api.Reports;
using MiBus.Api.Routes;
using MiBus.Api.Shifts;
using MiBus.Api.Tracking;
using MiBus.Api.Validation;
using MiBus.Api.Zones;
using Microsoft.OpenApi;

namespace MiBus.Api.Administration;

internal static class AdminEndpoints
{
    public const string RowVersionParameter = "rowVersion";

    public static IEndpointRouteBuilder MapAdministrationEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin").RequireAuthorization(AuthPolicies.TenantStaff);
        admin.MapLineEndpoints();
        admin.MapOwnerEndpoints();
        admin.MapBusEndpoints();
        admin.MapDriverEndpoints();
        admin.MapUserEndpoints();
        admin.MapRouteEndpoints();
        admin.MapZoneEndpoints();
        admin.MapFareEndpoints();
        admin.MapShiftEndpoints();
        admin.MapLiveEndpoints();
        admin.MapAlertEndpoints();
        admin.MapReportEndpoints();

        app.MapGroup("/platform").RequireAuthorization(AuthPolicies.Platform).MapTenantEndpoints();
        return app;
    }

    public static RouteHandlerBuilder ReadEndpoint(this RouteHandlerBuilder builder) =>
        builder
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    public static RouteHandlerBuilder WriteEndpoint(this RouteHandlerBuilder builder, string policy = AuthPolicies.TenantAdmin) =>
        builder
            .RequireAuthorization(policy)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

    public static RouteHandlerBuilder RequireQueryParameter(this RouteHandlerBuilder builder, string name) =>
        builder.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            foreach (var parameter in operation.Parameters ?? [])
            {
                if (parameter is OpenApiParameter openApiParameter && openApiParameter.Name == name)
                {
                    openApiParameter.Required = true;
                }
            }

            return Task.CompletedTask;
        });

    public static RouteHandlerBuilder WriteEndpoint<TRequest>(this RouteHandlerBuilder builder, string policy = AuthPolicies.TenantAdmin)
        where TRequest : class =>
        builder.WriteEndpoint(policy).WithRequestValidation<TRequest>();
}
