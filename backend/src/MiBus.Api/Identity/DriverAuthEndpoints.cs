using MiBus.Api.Auth;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Identity;

internal static class DriverAuthEndpoints
{
    public const string Tag = "DriverAuth";

    public static IEndpointRouteBuilder MapDriverAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/driver/auth").WithTags(Tag);

        group.MapPost("/login", LoginAsync)
            .WithName("DriverLogin")
            .WithSummary("Inicia sesión del chofer con CI y PIN")
            .WithDescription(
                "Devuelve un access token (15 min, cabecera Authorization: Bearer) y un refresh token. " +
                "El primer login correcto vincula el celular (deviceId) al chofer; con otro celular responde 403 device-not-linked. " +
                "Si el CI y el PIN son válidos en más de una central y no se envía tenantSlug, responde 409 tenant-selection-required.")
            .AnonymousLoginStep<DriverLoginRequest>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .Produces<TenantSelectionProblem>(StatusCodes.Status409Conflict, "application/problem+json");

        group.MapPost("/refresh", RefreshAsync)
            .WithName("DriverRefresh")
            .WithSummary("Renueva la sesión del chofer")
            .WithDescription(
                "Rota el refresh token (30 días deslizantes). Si otra solicitud lo rotó hace menos de 5 segundos responde " +
                "409 refresh-conflict sin revocar la sesión. Reenviar el token rotado desde el mismo celular entre 5 segundos " +
                "y 2 minutos después vuelve a rotar; cualquier otra reutilización revoca la sesión.")
            .AnonymousLoginStep<DriverRefreshRequest>(AuthRateLimiting.RefreshPolicy)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/logout", LogoutAsync)
            .WithName("DriverLogout")
            .WithSummary("Cierra la sesión del chofer")
            .WithDescription("Revoca la familia del refresh token. Responde 204 aunque el token no exista.")
            .AnonymousLoginStep<DriverLogoutRequest>();

        return app;
    }

    private static async Task<Results<Ok<DriverSessionResponse>, ProblemHttpResult>> LoginAsync(
        DriverLoginRequest request,
        DriverLoginService service,
        CancellationToken cancellationToken)
    {
        var result = await service.LoginAsync(request, cancellationToken);
        return result.Error is { } error ? AuthProblems.For(error) : TypedResults.Ok(result.Value!);
    }

    private static async Task<Results<Ok<DriverSessionResponse>, ProblemHttpResult>> RefreshAsync(
        DriverRefreshRequest request,
        DriverLoginService service,
        CancellationToken cancellationToken)
    {
        var result = await service.RefreshAsync(request, cancellationToken);
        return result.Error is { } error ? AuthProblems.For(error) : TypedResults.Ok(result.Value!);
    }

    private static async Task<NoContent> LogoutAsync(
        DriverLogoutRequest request,
        DriverLoginService service,
        CancellationToken cancellationToken)
    {
        await service.LogoutAsync(request, cancellationToken);
        return TypedResults.NoContent();
    }
}
