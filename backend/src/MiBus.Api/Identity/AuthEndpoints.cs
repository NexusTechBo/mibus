using System.Globalization;
using System.Security.Claims;
using MiBus.Api.Auth;
using MiBus.Api.Validation;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Identity;

internal static class AuthEndpoints
{
    public const string Tag = "Auth";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth").WithTags(Tag);

        group.MapPost("/login", LoginAsync)
            .WithName("Login")
            .WithSummary("Inicia sesión en el panel: paso 1 (correo y contraseña)")
            .WithDescription(
                "Valida correo y contraseña. Nunca crea la sesión directamente: devuelve el siguiente paso " +
                "(PasswordChangeRequired, MfaSetupRequired o MfaRequired) con un challengeToken de 5 minutos.")
            .AnonymousLoginStep<LoginRequest>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/login/mfa", VerifyMfaAsync)
            .WithName("VerifyLoginMfa")
            .WithSummary("Inicia sesión en el panel: paso 2 (código TOTP o código de recuperación)")
            .WithDescription(
                "Con un challengeToken de propósito Mfa y un código de 6 dígitos o un código de recuperación, " +
                "crea la sesión: deja las cookies httpOnly de acceso y de renovación.")
            .AnonymousLoginStep<MfaLoginRequest>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/mfa/setup", SetupMfaAsync)
            .WithName("SetupMfa")
            .WithSummary("Genera el secreto TOTP para activar la verificación en dos pasos")
            .WithDescription("Requiere un challengeToken de propósito MfaSetup. Cada llamada reemplaza el secreto pendiente.")
            .AnonymousLoginStep<MfaSetupRequest>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/mfa/confirm", ConfirmMfaAsync)
            .WithName("ConfirmMfa")
            .WithSummary("Confirma la verificación en dos pasos y crea la sesión")
            .WithDescription(
                "Valida el primer código TOTP, activa la verificación en dos pasos, devuelve 10 códigos de recuperación " +
                "(se muestran una sola vez) y deja las cookies de sesión.")
            .AnonymousLoginStep<MfaConfirmRequest>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/password/initial", SetInitialPasswordAsync)
            .WithName("SetInitialPassword")
            .WithSummary("Define la contraseña definitiva tras la contraseña temporal")
            .WithDescription(
                "Requiere un challengeToken de propósito PasswordInitial. Mínimo 10 caracteres y distinta del correo. " +
                "Devuelve el siguiente paso del login.")
            .AnonymousLoginStep<InitialPasswordRequest>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/refresh", RefreshAsync)
            .WithName("RefreshSession")
            .WithSummary("Renueva la sesión del panel")
            .WithDescription(
                "Usa la cookie de renovación, la rota, deja cookies nuevas y devuelve el vencimiento del nuevo token de acceso " +
                "(sessionExpiresAt) y los segundos que le faltan según el reloj del servidor (sessionExpiresInSeconds). Si no es válida, borra las cookies. " +
                "Si otra solicitud acaba de renovar la misma sesión responde 409 refresh-conflict sin cerrar la sesión: " +
                "el cliente debe reintentar con las cookies que ya recibió.")
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimiting.RefreshPolicy)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", LogoutAsync)
            .WithName("Logout")
            .WithSummary("Cierra la sesión del panel")
            .WithDescription("Revoca la familia del token de renovación y borra las cookies.")
            .AllowAnonymous();

        group.MapGet("/me", GetMeAsync)
            .WithName("GetMe")
            .WithSummary("Devuelve el usuario del panel con sesión iniciada")
            .RequireAuthorization(AuthPolicies.Panel)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/password/change", ChangePasswordAsync)
            .WithName("ChangePassword")
            .WithSummary("Cambia la contraseña del usuario del panel")
            .WithDescription("Cierra las demás sesiones del usuario y deja cookies nuevas para la sesión actual.")
            .RequireAuthorization(AuthPolicies.Panel)
            .WithRequestValidation<ChangePasswordRequest>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/mfa/recovery-codes", RegenerateRecoveryCodesAsync)
            .WithName("RegenerateRecoveryCodes")
            .WithSummary("Genera 10 códigos de recuperación nuevos")
            .WithDescription("Requiere un código TOTP válido. Invalida los códigos anteriores.")
            .RequireAuthorization(AuthPolicies.Panel)
            .RequireRateLimiting(AuthRateLimiting.Policy)
            .WithRequestValidation<RegenerateRecoveryCodesRequest>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    internal static RouteHandlerBuilder AnonymousLoginStep<TRequest>(
        this RouteHandlerBuilder builder,
        string rateLimitPolicy = AuthRateLimiting.Policy)
        where TRequest : class =>
        builder
            .AllowAnonymous()
            .RequireRateLimiting(rateLimitPolicy)
            .WithRequestValidation<TRequest>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static async Task<Results<Ok<LoginResponse>, ProblemHttpResult>> LoginAsync(
        LoginRequest request,
        PanelLoginService service,
        CancellationToken cancellationToken)
    {
        var result = await service.LoginAsync(request, cancellationToken);
        return result.Error is { } error ? AuthProblems.For(error) : TypedResults.Ok(result.Value!);
    }

    private static async Task<Results<Ok<LoginResponse>, ProblemHttpResult>> VerifyMfaAsync(
        MfaLoginRequest request,
        PanelLoginService service,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await service.VerifyMfaAsync(request, cancellationToken);
        if (result.Error is { } error)
        {
            return AuthProblems.For(error);
        }

        AuthCookies.Write(response, result.Value!.Session!);
        return TypedResults.Ok(result.Value.Response);
    }

    private static async Task<Results<Ok<MfaSetupResponse>, ProblemHttpResult>> SetupMfaAsync(
        MfaSetupRequest request,
        PanelLoginService service,
        CancellationToken cancellationToken)
    {
        var result = await service.SetupMfaAsync(request, cancellationToken);
        return result.Error is { } error ? AuthProblems.For(error) : TypedResults.Ok(result.Value!);
    }

    private static async Task<Results<Ok<MfaConfirmResponse>, ProblemHttpResult>> ConfirmMfaAsync(
        MfaConfirmRequest request,
        PanelLoginService service,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        var result = await service.ConfirmMfaAsync(request, cancellationToken);
        if (result.Error is { } error)
        {
            return AuthProblems.For(error);
        }

        AuthCookies.Write(response, result.Value!.Session);
        return TypedResults.Ok(result.Value.Response);
    }

    private static async Task<Results<Ok<LoginResponse>, ProblemHttpResult>> SetInitialPasswordAsync(
        InitialPasswordRequest request,
        PanelLoginService service,
        CancellationToken cancellationToken)
    {
        var result = await service.SetInitialPasswordAsync(request, cancellationToken);
        return result.Error is { } error ? AuthProblems.For(error) : TypedResults.Ok(result.Value!);
    }

    private static async Task<Results<Ok<RefreshResponse>, ProblemHttpResult>> RefreshAsync(
        HttpRequest request,
        HttpResponse response,
        PanelSessionService service,
        CancellationToken cancellationToken)
    {
        var result = await service.RefreshAsync(AuthCookies.ReadRefreshToken(request), cancellationToken);
        if (result.Error is { } error)
        {
            if (error.Code != AuthErrorCode.RefreshConflict)
            {
                AuthCookies.Clear(response);
            }

            return AuthProblems.For(error);
        }

        AuthCookies.Write(response, result.Value!);
        var me = result.Value!.Me;
        return TypedResults.Ok(new RefreshResponse(me.SessionExpiresAt, me.SessionExpiresInSeconds));
    }

    private static async Task<NoContent> LogoutAsync(
        HttpRequest request,
        HttpResponse response,
        PanelSessionService service,
        CancellationToken cancellationToken)
    {
        await service.LogoutAsync(AuthCookies.ReadRefreshToken(request), cancellationToken);
        AuthCookies.Clear(response);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MeResponse>, ProblemHttpResult>> GetMeAsync(
        ClaimsPrincipal user,
        PanelSessionService service,
        CancellationToken cancellationToken)
    {
        var me = TryGetUserId(user, out var userId) && TryGetExpiration(user, out var sessionExpiresAt)
            ? await service.GetMeAsync(userId, sessionExpiresAt, cancellationToken)
            : null;
        return me is null ? AuthProblems.For(AuthError.InvalidCredentials) : TypedResults.Ok(me);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangePasswordAsync(
        ChangePasswordRequest request,
        ClaimsPrincipal user,
        HttpResponse response,
        PanelSessionService service,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(user, out var userId))
        {
            return AuthProblems.For(AuthError.InvalidCredentials);
        }

        var result = await service.ChangePasswordAsync(userId, request, cancellationToken);
        if (result.Error is { } error)
        {
            return AuthProblems.For(error);
        }

        AuthCookies.Write(response, result.Value!);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, ProblemHttpResult>> RegenerateRecoveryCodesAsync(
        RegenerateRecoveryCodesRequest request,
        ClaimsPrincipal user,
        PanelSessionService service,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(user, out var userId))
        {
            return AuthProblems.For(AuthError.InvalidCredentials);
        }

        var result = await service.RegenerateRecoveryCodesAsync(userId, request, cancellationToken);
        return result.Error is { } error ? AuthProblems.For(error) : TypedResults.Ok(result.Value!);
    }

    private static bool TryGetUserId(ClaimsPrincipal user, out Guid userId) =>
        Guid.TryParse(user.FindFirstValue(AuthClaimTypes.Subject), CultureInfo.InvariantCulture, out userId) && userId != Guid.Empty;

    private static bool TryGetExpiration(ClaimsPrincipal user, out DateTimeOffset expiresAt)
    {
        var parsed = long.TryParse(user.FindFirstValue(AuthClaimTypes.Expiration), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds);
        expiresAt = parsed ? DateTimeOffset.FromUnixTimeSeconds(seconds) : default;
        return parsed;
    }
}
