using MiBus.Api.Validation;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace MiBus.Api.Identity;

public sealed record TenantSelectionProblem(
    string Type,
    string Title,
    int Status,
    string? Detail,
    IReadOnlyList<DriverTenantOption> Tenants);

internal static class AuthProblems
{
    public const string InvalidCredentials = "invalid-credentials";
    public const string InvalidChallenge = "invalid-challenge";
    public const string InvalidRefreshToken = "invalid-refresh-token";
    public const string TenantSuspended = "tenant-suspended";
    public const string DriverSuspended = "driver-suspended";
    public const string DeviceNotLinked = "device-not-linked";
    public const string TenantSelectionRequired = "tenant-selection-required";
    public const string RefreshConflict = "refresh-conflict";
    public const string MfaUnavailable = "mfa-unavailable";

    public static ProblemHttpResult For(AuthError error) => error.Code switch
    {
        AuthErrorCode.InvalidCredentials => Problem(
            StatusCodes.Status401Unauthorized, InvalidCredentials, "Datos de acceso incorrectos", "Los datos de acceso no son correctos."),
        AuthErrorCode.InvalidChallenge => Problem(
            StatusCodes.Status401Unauthorized, InvalidChallenge, "La verificación expiró", "Vuelva a iniciar sesión."),
        AuthErrorCode.InvalidRefreshToken => Problem(
            StatusCodes.Status401Unauthorized, InvalidRefreshToken, "La sesión expiró", "Vuelva a iniciar sesión."),
        AuthErrorCode.TenantSuspended => Problem(
            StatusCodes.Status403Forbidden, TenantSuspended, "Central suspendida", "La central está suspendida. Comuníquese con MiBus."),
        AuthErrorCode.DriverSuspended => Problem(
            StatusCodes.Status403Forbidden, DriverSuspended, "Chofer suspendido", "Su cuenta está suspendida. Comuníquese con la central."),
        AuthErrorCode.DeviceNotLinked => Problem(
            StatusCodes.Status403Forbidden,
            DeviceNotLinked,
            "Celular no vinculado",
            "Su cuenta está vinculada a otro celular. Pida a la central que lo desvincule."),
        AuthErrorCode.RefreshConflict => Problem(
            StatusCodes.Status409Conflict,
            RefreshConflict,
            "La sesión se acaba de renovar",
            "Otra solicitud renovó esta sesión hace un momento. Reintente con el token más reciente."),
        AuthErrorCode.MfaUnavailable => Problem(
            StatusCodes.Status503ServiceUnavailable,
            MfaUnavailable,
            "Verificación no disponible",
            "No se pudo verificar el código en este momento. Comuníquese con el administrador."),
        AuthErrorCode.TenantSelectionRequired => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: TenantSelectionRequired,
            title: "Elija su central",
            detail: "Su CI está registrado en más de una central. Elija con cuál quiere ingresar.",
            extensions: new Dictionary<string, object?> { ["tenants"] = error.Tenants ?? [] }),
        AuthErrorCode.PasswordRejected => TypedResults.Problem(new HttpValidationProblemDetails(
            new Dictionary<string, string[]> { ["newPassword"] = [error.Detail ?? string.Empty] })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = ValidationFilter<object>.Title,
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(error), error.Code, null),
    };

    private static ProblemHttpResult Problem(int status, string type, string title, string detail) =>
        TypedResults.Problem(statusCode: status, type: type, title: title, detail: detail);
}
