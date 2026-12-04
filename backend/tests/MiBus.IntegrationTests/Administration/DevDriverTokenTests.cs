using System.Net;
using System.Text;
using System.Text.Json;
using MiBus.Api.Auth;
using MiBus.Api.Bootstrap;
using MiBus.Api.Tenancy;
using MiBus.Application.Identity.Login;
using MiBus.Application.Shifts;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MiBus.IntegrationTests.Administration;

public sealed class DevDriverTokenTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task InDevelopment_IssuesALongLivedDriverJwt_AndBindsADevelopmentDeviceIfNeeded()
    {
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        var output = new StringWriter();
        var errors = new StringWriter();

        var exitCode = await DevDriverTokenCommand.RunAsync(
            CreateBuilder("Development"),
            ["dev-driver-token", "--ci", driver.Ci.ToLowerInvariant(), "--tenant", tenant.Slug, "--hours", "48"],
            output,
            errors);

        Assert.Equal(0, exitCode);
        var token = output.ToString().Trim();
        Assert.DoesNotContain('\n', token);
        Assert.Contains(DevelopmentDriverAccess.DeviceId, errors.ToString(), StringComparison.Ordinal);
        Assert.Contains("se vinculó", errors.ToString(), StringComparison.Ordinal);
        Assert.Equal(DevelopmentDriverAccess.DeviceId, await database.AdminScalarAsync<string>("SELECT device_id FROM drivers WHERE id = @id", driver.Id, _ct));
        Assert.Equal(1, await database.CountAuditAsync(AuthAuditActions.DriverDeviceBound, driver.Id, _ct));
        var audit = await database.AdminScalarAsync<string>(
            "SELECT actor_type || ':' || (actor_id IS NULL) || ':' || (data->>'source') FROM audit_logs WHERE entity_id = @id AND action = 'driver.device_bound'",
            driver.Id,
            _ct);
        Assert.Equal("System:true:dev-driver-token", audit);
        var claims = Payload(token);
        Assert.Equal("mibus-driver", claims.GetProperty("aud").GetString());
        Assert.Equal(driver.Id.ToString(), claims.GetProperty("driver_id").GetString());
        Assert.Equal(tenant.Id.ToString(), claims.GetProperty("tenant_id").GetString());
        Assert.Equal(DevelopmentDriverAccess.DeviceId, claims.GetProperty("device_id").GetString());
        Assert.Equal(48 * 3600, claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64());

        await using var api = new IdentityApiFactory(
            database,
            settings: new Dictionary<string, string> { ["Auth:Jwt:SigningKey"] = DevelopmentAuthKeys.JwtSigningKey });
        using var client = api.CreateApiClient();
        using var response = await client.GetWithAsync("/driver/me/assignment", _ct, bearer: token);
        var assignment = await response.ExpectAsync<DriverAssignmentResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal("Chofer de Prueba", assignment.Driver.Name);
    }

    [Fact]
    public async Task WithALinkedDevice_UsesIt_WithoutRebinding()
    {
        var fleet = await database.CreateFleetAsync(_ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);
        var slug = await database.AdminScalarAsync<string>("SELECT slug FROM tenants WHERE id = @id", fleet.TenantId, _ct);
        var stamp = await database.AdminScalarAsync<string>("SELECT security_stamp FROM drivers WHERE id = @id", driver.Id, _ct);
        var output = new StringWriter();
        var errors = new StringWriter();

        var exitCode = await DevDriverTokenCommand.RunAsync(
            CreateBuilder("Development"), ["dev-driver-token", "--tenant", slug!, "--ci", driver.Ci], output, errors);

        Assert.Equal(0, exitCode);
        Assert.Equal(driver.DeviceId, Payload(output.ToString().Trim()).GetProperty("device_id").GetString());
        Assert.DoesNotContain("se vinculó", errors.ToString(), StringComparison.Ordinal);
        Assert.Contains($"ya tiene vinculado el celular '{driver.DeviceId}'", errors.ToString(), StringComparison.Ordinal);
        Assert.Equal(stamp, await database.AdminScalarAsync<string>("SELECT security_stamp FROM drivers WHERE id = @id", driver.Id, _ct));
        Assert.Equal(72 * 3600, Payload(output.ToString().Trim()).GetProperty("exp").GetInt64() - Payload(output.ToString().Trim()).GetProperty("iat").GetInt64());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task OutsideDevelopment_Fails(string environment)
    {
        var output = new StringWriter();
        var errors = new StringWriter();

        var exitCode = await DevDriverTokenCommand.RunAsync(CreateBuilder(environment), ["dev-driver-token", "--ci", "7000001"], output, errors);

        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("solo se puede ejecutar en Development", errors.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithASigningKeyThatIsNotTheDevelopmentOne_Fails()
    {
        var builder = CreateBuilder("Development");
        builder.Configuration["Auth:Jwt:SigningKey"] = TestKeys.JwtSigningKey;
        var output = new StringWriter();
        var errors = new StringWriter();

        var exitCode = await DevDriverTokenCommand.RunAsync(builder, ["dev-driver-token", "--ci", "7000001"], output, errors);

        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("clave de desarrollo", errors.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownDriverOrRemoteDatabase_Fails()
    {
        var tenant = await database.CreateTenantAsync(_ct);
        var unknown = new StringWriter();
        var remote = new StringWriter();
        var remoteBuilder = CreateBuilder("Development");
        remoteBuilder.Configuration["ConnectionStrings:Platform"] =
            new NpgsqlConnectionStringBuilder(database.PlatformConnectionString) { Host = "db.mibus.bo" }.ConnectionString;

        var unknownExit = await DevDriverTokenCommand.RunAsync(
            CreateBuilder("Development"), ["dev-driver-token", "--ci", "999999999", "--tenant", tenant.Slug], TextWriter.Null, unknown);
        var remoteExit = await DevDriverTokenCommand.RunAsync(remoteBuilder, ["dev-driver-token", "--ci", "1"], TextWriter.Null, remote);

        Assert.Equal(1, unknownExit);
        Assert.Contains("No existe un chofer", unknown.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, remoteExit);
        Assert.Contains("db.mibus.bo", remote.ToString(), StringComparison.Ordinal);
    }

    private WebApplicationBuilder CreateBuilder(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:App"] = database.AppConnectionString,
            ["ConnectionStrings:Platform"] = database.PlatformConnectionString,
            ["ConnectionStrings:Public"] = database.PublicConnectionString,
            ["Auth:Jwt:SigningKey"] = DevelopmentAuthKeys.JwtSigningKey,
        });
        builder.Services.AddTenancyAndPersistence();
        return builder;
    }

    private static JsonElement Payload(string token)
    {
        var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
        using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        return document.RootElement.Clone();
    }
}
