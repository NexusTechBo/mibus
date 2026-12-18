using System.Globalization;
using FluentValidation;
using MiBus.Api.Shifts;
using MiBus.Api.Validation;
using MiBus.Application.Common;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Common;
using MiBus.Infrastructure.Persistence;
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
        if (exception is LiveStateUnavailableException)
        {
            httpContext.Response.Headers.RetryAfter = LiveUnavailableRetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            httpContext.Response.Headers.CacheControl = "no-store";
        }

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    public const int LiveUnavailableRetryAfterSeconds = 5;

    internal static ProblemDetails? ToProblem(Exception exception) => exception switch
    {
        LiveStateUnavailableException unavailable => Problem(
            StatusCodes.Status503ServiceUnavailable,
            ApiProblems.LiveUnavailable,
            "Ubicación en vivo no disponible",
            unavailable.Message),
        ValidationException validation => new HttpValidationProblemDetails(Group(validation))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = ValidationFilter<object>.Title,
        },
        ShiftRuleException rule => ShiftProblems.For(rule),
        ConcurrencyConflictException concurrency => Problem(
            StatusCodes.Status409Conflict,
            ApiProblems.ConcurrencyConflict,
            "Registro modificado por otro usuario",
            concurrency.Message),
        ConflictException conflict => Problem(StatusCodes.Status409Conflict, ApiProblems.Conflict, "No se puede completar la operación", conflict.Message),
        DomainException domain => Problem(StatusCodes.Status422UnprocessableEntity, ApiProblems.BusinessRule, "Datos no aceptados", domain.Message),
        DbUpdateConcurrencyException => Problem(
            StatusCodes.Status409Conflict,
            ApiProblems.Conflict,
            "No se puede completar la operación",
            "Otra persona modificó este registro al mismo tiempo. Vuelva a cargarlo e intente de nuevo."),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ObjectNotInPrerequisiteState } notDraft } =>
            NotADraft(notDraft),
        PostgresException { SqlState: PostgresErrorCodes.ObjectNotInPrerequisiteState } notDraft => NotADraft(notDraft),
        DbUpdateException { InnerException: PostgresException { SqlState: DatabaseErrorCodes.ShiftClosed } }
            or PostgresException { SqlState: DatabaseErrorCodes.ShiftClosed } => ShiftProblems.For(ShiftRuleException.ShiftClosed()),
        DbUpdateException { InnerException: PostgresException { SqlState: DatabaseErrorCodes.ZoneOverlap } overlap } => ZoneOverlap(overlap),
        PostgresException { SqlState: DatabaseErrorCodes.ZoneOverlap } overlap => ZoneOverlap(overlap),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected } }
            or PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected } => Problem(
                StatusCodes.Status409Conflict,
                ApiProblems.Conflict,
                "No se puede completar la operación",
                "Otra persona modificó este registro al mismo tiempo. Vuelva a cargarlo e intente de nuevo."),
        DbUpdateException
        {
            InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: DatabaseConstraints.AlertSettingsPerTenant }
        } => Problem(
            StatusCodes.Status409Conflict,
            ApiProblems.ConcurrencyConflict,
            "Registro modificado por otro usuario",
            new ConcurrencyConflictException().Message),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique } =>
            Duplicate(unique.ConstraintName),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } => Problem(
            StatusCodes.Status409Conflict,
            ApiProblems.Conflict,
            "No se puede completar la operación",
            "El registro está relacionado con otros datos que no existen o que lo siguen usando."),
        _ => null,
    };

    public const string ZoneIdExtension = "zoneId";

    private static ProblemDetails ZoneOverlap(PostgresException exception)
    {
        var problem = Problem(StatusCodes.Status422UnprocessableEntity, ApiProblems.BusinessRule, "Datos no aceptados", exception.MessageText);
        if (Guid.TryParse(exception.Hint, CultureInfo.InvariantCulture, out var zoneId))
        {
            problem.Extensions[ZoneIdExtension] = zoneId.ToString();
        }

        return problem;
    }

    private static ProblemDetails NotADraft(PostgresException exception) => Problem(
        StatusCodes.Status409Conflict,
        ApiProblems.Conflict,
        "No se puede completar la operación",
        exception.TableName is { } table && table.StartsWith("fare_", StringComparison.Ordinal)
            ? "La tarifa ya fue publicada o archivada y no es un borrador: no se puede modificar ni eliminar. Vuelva a cargarla."
            : "La ruta ya fue publicada o archivada y no es un borrador: no se puede modificar ni eliminar. Vuelva a cargarla.");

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
            .GroupBy(error => ProblemFields.Name(error.PropertyName), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).Distinct().ToArray(), StringComparer.Ordinal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Solicitud rechazada con {Status} {Type} ({Exception}).")]
    private static partial void LogHandled(ILogger logger, int status, string type, string exception);
}

internal static class ApiProblems
{
    public const string Conflict = "conflict";
    public const string ConcurrencyConflict = "concurrency-conflict";
    public const string Duplicate = "duplicate";
    public const string BusinessRule = "business-rule";
    public const string LiveUnavailable = "live-unavailable";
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
        ["ix_zones_tenant_id_name_active"] = ("name", "Ya existe una zona activa con ese nombre."),
        ["ix_fare_tables_line_id_draft"] = ("lineId", "Ya existe un borrador de tarifas para esta línea."),
        ["ix_fare_tables_line_id_version"] = ("lineId", "Otra persona creó una versión de esta tarifa al mismo tiempo. Vuelva a intentar."),
        ["ix_fare_rules_segment_category"] = ("rules", "Otra persona modificó esta tarifa al mismo tiempo. Vuelva a cargarla."),
        ["ix_shifts_bus_id_active"] = ("busId", "El bus ya tiene un turno activo."),
        ["ix_shifts_driver_id_active"] = ("driverId", "El chofer ya tiene un turno activo."),
        ["ix_trips_shift_id_open"] = ("direction", "Otra solicitud cambió el sentido al mismo tiempo. Vuelva a cargar el turno."),
        ["ix_trips_shift_id_sequence"] = ("direction", "Otra solicitud cambió el sentido al mismo tiempo. Vuelva a cargar el turno."),
    };

    public static (string? Field, string Message) Describe(string? constraintName) =>
        constraintName is not null && Known.TryGetValue(constraintName, out var known)
            ? known
            : (null, "Ya existe un registro con esos datos.");
}
