using FluentValidation;
using FluentValidation.Results;
using MiBus.Api.Errors;
using MiBus.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.UnitTests.Errors;

public sealed class ApiExceptionHandlerTests
{
    [Fact]
    public void RouteTriggerRejection_IsAConflictWithAUserMessage()
    {
        var trigger = new PostgresException("La ruta no es un borrador.", "ERROR", "ERROR", PostgresErrorCodes.ObjectNotInPrerequisiteState);

        foreach (var exception in new Exception[] { new DbUpdateException("save", trigger), trigger })
        {
            var problem = ApiExceptionHandler.ToProblem(exception);

            Assert.NotNull(problem);
            Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
            Assert.Equal("conflict", problem.Type);
            Assert.Contains("no es un borrador", problem.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void FareTriggerRejection_IsAConflictThatTalksAboutTheFare()
    {
        var trigger = new PostgresException(
            "La tarifa no es un borrador.", "ERROR", "ERROR", PostgresErrorCodes.ObjectNotInPrerequisiteState, tableName: "fare_rules");

        var problem = ApiExceptionHandler.ToProblem(new DbUpdateException("save", trigger));

        Assert.NotNull(problem);
        Assert.Equal((StatusCodes.Status409Conflict, "conflict"), (problem.Status, problem.Type));
        Assert.StartsWith("La tarifa ya fue publicada", problem.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ZoneOverlap_IsABusinessRuleWithTheDatabaseMessage()
    {
        var overlap = new PostgresException(
            "La zona se superpone con la zona «Cercado».", "ERROR", "ERROR", DatabaseErrorCodes.ZoneOverlap, tableName: "zones");

        foreach (var exception in new Exception[] { new DbUpdateException("save", overlap), overlap })
        {
            var problem = ApiExceptionHandler.ToProblem(exception);

            Assert.NotNull(problem);
            Assert.Equal((StatusCodes.Status422UnprocessableEntity, "business-rule"), (problem.Status, problem.Type));
            Assert.Equal("La zona se superpone con la zona «Cercado».", problem.Detail);
            Assert.False(problem.Extensions.ContainsKey("zoneId"));
        }
    }

    [Fact]
    public void ZoneOverlap_CarriesTheIdOfTheOtherZone()
    {
        var zoneId = Guid.CreateVersion7();
        var overlap = new PostgresException(
            "La zona se superpone con la zona «Cercado » Norte».", "ERROR", "ERROR", DatabaseErrorCodes.ZoneOverlap, hint: zoneId.ToString(), tableName: "zones");

        foreach (var exception in new Exception[] { new DbUpdateException("save", overlap), overlap })
        {
            var problem = ApiExceptionHandler.ToProblem(exception);

            Assert.NotNull(problem);
            Assert.Equal(zoneId.ToString(), problem.Extensions["zoneId"]);
        }
    }

    [Fact]
    public void Deadlock_IsAConflict()
    {
        var deadlock = new PostgresException("deadlock detected", "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected);

        foreach (var exception in new Exception[] { new DbUpdateException("save", deadlock), deadlock })
        {
            Assert.Equal(StatusCodes.Status409Conflict, ApiExceptionHandler.ToProblem(exception)?.Status);
        }
    }

    [Fact]
    public void ValidationErrors_OfNestedProperties_AreCamelCasedSegmentBySegment()
    {
        var validation = new ValidationException([new ValidationFailure("Rules[3].OriginZoneId", "x"), new ValidationFailure("Geometry", "y")]);

        var problem = Assert.IsType<HttpValidationProblemDetails>(ApiExceptionHandler.ToProblem(validation));

        Assert.Equal(["geometry", "rules[3].originZoneId"], problem.Errors.Keys.Order(StringComparer.Ordinal));
    }
}
