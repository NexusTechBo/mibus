using MiBus.Application.Platform.Bootstrap;
using MiBus.Domain.Common;
using MiBus.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Api.Bootstrap;

internal static class CreatePlatformAdminCommand
{
    public const string Name = "create-platform-admin";

    private const string Usage =
        "Uso: dotnet run --project backend/src/MiBus.Api -- create-platform-admin --email <correo> --name \"<nombre completo>\"";

    public static bool IsRequested(string[] args) =>
        args.Length > 0 && string.Equals(args[0], Name, StringComparison.Ordinal);

    public static async Task<int> RunAsync(WebApplicationBuilder builder, string[] args, TextWriter output, TextWriter error)
    {
        if (!TryParse(args, out var email, out var fullName))
        {
            await error.WriteLineAsync(Usage);
            return 64;
        }

        if (!CommandConnections.HasMigrator(builder.Configuration))
        {
            await error.WriteLineAsync(CommandConnections.MissingMigratorMessage);
            return 2;
        }

        builder.Services.AddPlatformBootstrapPersistence();
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<PlatformAdminBootstrapper>()
                .CreateAsync(email, fullName, CancellationToken.None);
            if (result.Status == PlatformAdminBootstrapStatus.AlreadyExists)
            {
                await output.WriteLineAsync($"Ya existe un PlatformAdmin con el correo {result.Email}; no se cambió nada.");
                return 0;
            }

            await output.WriteLineAsync($"PlatformAdmin {result.Email} creado.");
            await output.WriteLineAsync($"Contraseña temporal (se muestra una sola vez): {result.TemporaryPassword}");
            await output.WriteLineAsync("En su primer ingreso la cambia y configura la verificación en dos pasos.");
            return 0;
        }
        catch (DomainException exception)
        {
            await error.WriteLineAsync(exception.Message);
            return 1;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await error.WriteLineAsync("Ese correo ya está registrado por un usuario de una central.");
            return 1;
        }
        catch (Exception exception) when (exception is DbUpdateException or NpgsqlException)
        {
            await error.WriteLineAsync($"No se pudo crear el PlatformAdmin: {exception.InnerException?.Message ?? exception.Message}");
            return 1;
        }
    }

    internal static bool TryParse(string[] args, out string email, out string fullName)
    {
        email = fullName = string.Empty;
        if ((args.Length - 1) % 2 != 0)
        {
            return false;
        }

        for (var i = 1; i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--email":
                    email = args[i + 1];
                    break;
                case "--name":
                    fullName = args[i + 1];
                    break;
                default:
                    return false;
            }
        }

        return !string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(fullName);
    }
}
