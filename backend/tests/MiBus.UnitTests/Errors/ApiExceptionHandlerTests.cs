using MiBus.Api.Errors;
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
}
