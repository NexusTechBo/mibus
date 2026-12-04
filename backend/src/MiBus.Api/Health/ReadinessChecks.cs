using System.Text.Json;
using MiBus.Infrastructure.Persistence;
using MiBus.Infrastructure.Tracking.History;
using MiBus.Infrastructure.Tracking.Live;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MiBus.Api.Health;

internal static class ReadinessChecks
{
    public const string ReadyTag = "ready";
    public const string LivenessPath = "/health";
    public const string ReadinessPath = "/health/ready";

    public static IServiceCollection AddReadinessChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", HealthStatus.Unhealthy, [ReadyTag], TimeSpan.FromSeconds(3))
            .AddCheck<RedisHealthCheck>("redis", HealthStatus.Degraded, [ReadyTag], TimeSpan.FromSeconds(1))
            .AddCheck<PositionsWriterHealthCheck>("positions-writer", HealthStatus.Degraded, [ReadyTag])
            .AddCheck<PositionPartitionsHealthCheck>("positions-partitions", HealthStatus.Degraded, [ReadyTag], TimeSpan.FromSeconds(3));
        return services;
    }

    public static IEndpointRouteBuilder MapReadinessChecks(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks(LivenessPath, new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks(ReadinessPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(ReadyTag),
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
            ResponseWriter = WriteAsync,
        });
        return app;
    }

    private static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        return JsonSerializer.SerializeAsync(
            context.Response.Body,
            new
            {
                status = report.Status.ToString(),
                checks = report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Status.ToString(), StringComparer.Ordinal),
            },
            cancellationToken: context.RequestAborted);
    }

    private sealed class PostgresHealthCheck(PostgresReadinessProbe probe) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            await probe.CheckAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
    }

    private sealed class RedisHealthCheck(RedisConnection connection) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            await connection.PingAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(context.Registration.FailureStatus, "Redis no responde.");
    }

    private sealed class PositionsWriterHealthCheck(PositionHistoryWriter writer, TimeProvider timeProvider) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(writer.IsDegraded(timeProvider.GetUtcNow())
                ? new HealthCheckResult(
                    context.Registration.FailureStatus,
                    $"Historial de posiciones atrasado: {writer.Pending} de {writer.Capacity} en espera.")
                : HealthCheckResult.Healthy());
    }

    private sealed class PositionPartitionsHealthCheck(PositionPartitionProbe probe, TimeProvider timeProvider) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            var now = timeProvider.GetUtcNow();
            return await probe.NextMonthExistsAsync(now, cancellationToken)
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(
                    context.Registration.FailureStatus,
                    $"Falta la partición {PositionPartitionProbe.NextMonthPartition(now)} del historial: revise la tarea de particiones del Worker.");
        }
    }
}
