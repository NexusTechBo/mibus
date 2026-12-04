using MiBus.Api.Auth;
using MiBus.Api.Fares;
using MiBus.Api.Fleet;
using MiBus.Api.Identity;
using MiBus.Api.Organization;
using MiBus.Api.Platform;
using MiBus.Api.Routes;
using MiBus.Api.Shifts;
using MiBus.Api.Tracking;
using MiBus.Api.Validation;
using MiBus.Api.Zones;

namespace MiBus.Api.Administration;

internal static class AdminEndpoints
{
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

    public static RouteHandlerBuilder WriteEndpoint<TRequest>(this RouteHandlerBuilder builder, string policy = AuthPolicies.TenantAdmin)
        where TRequest : class =>
        builder.WriteEndpoint(policy).WithRequestValidation<TRequest>();
}
