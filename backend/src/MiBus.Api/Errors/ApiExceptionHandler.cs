using System.Text.Json;
using FluentValidation;
using MiBus.Api.Validation;
using MiBus.Application.Common;
using MiBus.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Api.Errors;

internal sealed partial class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = ToProblem(exception);
        if (problem is null)
        {
            return false;
        }

        LogHandled(logger, problem.Status ?? 0, problem.Type ?? string.Empty, exception.GetType().Name);
        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    internal static ProblemDetails? ToProblem(Exception exception) => exception switch
    {
        ValidationException validation => new HttpValidationProblemDetails(Group(validation))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = ValidationFilter<object>.Title,
        },
        ConflictException conflict => Problem(StatusCodes.Status409Conflict, ApiProblems.Conflict, "No se puede completar la operación", conflict.Message),
        DomainException domain => Problem(StatusCodes.Status422UnprocessableEntity, ApiProblems.BusinessRule, "Datos no aceptados", domain.Message),
        DbUpdateConcurrencyException => Problem(
            StatusCodes.Status409Conflict,
            ApiProblems.Conflict,
            "No se puede completar la operación",
            "Otra persona modificó este registro al mismo tiempo. Vuelva a cargarlo e intente de nuevo."),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ObjectNotInPrerequisiteState } }
            or PostgresException { SqlState: PostgresErrorCodes.ObjectNotInPrerequisiteState } => Problem(
                StatusCodes.Status409Conflict,
                ApiProblems.Conflict,
                "No se puede completar la operación",
                "La ruta ya fue publicada o archivada y no es un borrador: no se puede modificar ni eliminar. Vuelva a cargarla."),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique } =>
            Duplicate(unique.ConstraintName),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } => Problem(
            StatusCodes.Status409Conflict,
            ApiProblems.Conflict,
            "No se puede completar la operación",
            "El registro está relacionado con otros datos que no existen o que lo siguen usando."),
        _ => null,
    };

    private static ProblemDetails Duplicate(string? constraintName)
    {
        var (field, message) = UniqueConstraints.Describe(constraintName);
        var problem = Problem(StatusCodes.Status409Conflict, ApiProblems.Duplicate, "Dato duplicado", message);
        if (field is not null)
        {
            problem.Extensions["field"] = field;
        }

        return problem;
    }

    private static ProblemDetails Problem(int status, string type, string title, string detail) =>
        new() { Status = status, Type = type, Title = title, Detail = detail };

    private static Dictionary<string, string[]> Group(ValidationException validation) =>
        validation.Errors
            .GroupBy(error => JsonNamingPolicy.CamelCase.ConvertName(error.PropertyName), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).Distinct().ToArray(), StringComparer.Ordinal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Solicitud rechazada con {Status} {Type} ({Exception}).")]
    private static partial void LogHandled(ILogger logger, int status, string type, string exception);
}

internal static class ApiProblems
{
    public const string Conflict = "conflict";
    public const string Duplicate = "duplicate";
    public const string BusinessRule = "business-rule";
}

internal static class UniqueConstraints
{
    private static readonly Dictionary<string, (string Field, string Message)> Known = new(StringComparer.Ordinal)
    {
        ["ix_buses_plate"] = ("plate", "Esta placa ya está registrada."),
        ["ix_buses_tenant_id_line_id_internal_number"] = ("internalNumber", "Ya existe un bus con ese número interno en la línea."),
        ["ix_drivers_tenant_id_ci"] = ("ci", "Ese CI ya está registrado en la central."),
        ["ix_owners_tenant_id_ci"] = ("ci", "Ese CI ya está registrado en la central."),
        ["ix_users_email"] = ("email", "Ese correo ya está registrado."),
        ["ix_lines_tenant_id_code"] = ("code", "Ya existe una línea con ese código."),
        ["ix_tenants_slug"] = ("slug", "Ya existe una central con ese identificador."),
        ["ix_routes_line_id_direction_draft"] = ("direction", "Ya existe un borrador de ruta para esta línea y sentido."),
        ["ix_routes_line_id_direction_published"] = ("direction", "Otra persona publicó una ruta para esta línea y sentido al mismo tiempo."),
        ["ix_routes_line_id_direction_version"] = ("direction", "Otra persona creó una versión de esta ruta al mismo tiempo. Vuelva a intentar."),
    };

    public static (string? Field, string Message) Describe(string? constraintName) =>
        constraintName is not null && Known.TryGetValue(constraintName, out var known)
            ? known
            : (null, "Ya existe un registro con esos datos.");
}
