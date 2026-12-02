using System.Net;
using System.Text.RegularExpressions;
using MiBus.Api.Identity;
using MiBus.Api.Seeding;
using MiBus.Api.Tenancy;
using MiBus.Application.Identity;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Application.Platform.Seeding;
using MiBus.Infrastructure.Identity;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;

namespace MiBus.IntegrationTests.Administration;

public sealed partial class DevelopmentSeedTests(PostgresFixture database)
{
    private const string CountsSql = """
        SELECT (SELECT count(*) FROM tenants WHERE id = @id)
             + (SELECT count(*) FROM users WHERE tenant_id = @id OR email = 'plataforma@mibus.dev')
             + (SELECT count(*) FROM lines WHERE tenant_id = @id)
             + (SELECT count(*) FROM owners WHERE tenant_id = @id)
             + (SELECT count(*) FROM buses WHERE tenant_id = @id)
             + (SELECT count(*) FROM drivers WHERE tenant_id = @id)
        """;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seed_IsIdempotent_UsesThePocIds_AndItsAccountsCanSignIn()
    {
        var first = new StringWriter();
        var second = new StringWriter();
        var errors = new StringWriter();

        Assert.Equal(0, await SeedCommand.RunAsync(CreateBuilder("Development"), first, errors));
        var countsAfterFirst = await database.AdminScalarAsync<long>(CountsSql, DevelopmentSeeder.TenantId, _ct);
        var stampsAfterFirst = await database.AdminScalarAsync<string>(
            "SELECT string_agg(security_stamp, ',' ORDER BY id) FROM users WHERE tenant_id = @id", DevelopmentSeeder.TenantId, _ct);
        Assert.Equal(0, await SeedCommand.RunAsync(CreateBuilder("Development"), second, errors));

        Assert.Equal(string.Empty, errors.ToString());
        Assert.Contains("y sus usuarios creados", first.ToString(), StringComparison.Ordinal);
        Assert.Contains("ya existía", second.ToString(), StringComparison.Ordinal);
        Assert.Equal(1 + 3 + 1 + 2 + 2 + 2, countsAfterFirst);
        Assert.Equal(countsAfterFirst, await database.AdminScalarAsync<long>(CountsSql, DevelopmentSeeder.TenantId, _ct));
        Assert.Equal(stampsAfterFirst, await database.AdminScalarAsync<string>(
            "SELECT string_agg(security_stamp, ',' ORDER BY id) FROM users WHERE tenant_id = @id", DevelopmentSeeder.TenantId, _ct));
        Assert.Equal("12", await database.AdminScalarAsync<string>(
            "SELECT internal_number FROM buses WHERE id = @id AND line_id = '00000000-0000-0000-0000-000000000105'", DevelopmentSeeder.Bus12Id, _ct));
        Assert.Equal("27", await database.AdminScalarAsync<string>("SELECT internal_number FROM buses WHERE id = @id", DevelopmentSeeder.Bus27Id, _ct));
        Assert.Equal("#0E6B55", await database.AdminScalarAsync<string>("SELECT color FROM lines WHERE id = @id", DevelopmentSeeder.LineId, _ct));

        var secret = Base32Encoding.ToBytes(TotpSecretPattern().Match(first.ToString()).Groups[1].Value);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        var driver = await client.DriverLoginAsync("7000001", "111111", "seed-phone", _ct);
        Assert.Equal(DevelopmentSeeder.TenantId, driver.Driver.Tenant.Id);

        var tenantAdmin = new SeededUser(Guid.Empty, DevelopmentSeeder.TenantId, DevelopmentSeeder.TenantAdminEmail, DevelopmentSeeder.Password, secret);
        var cookies = await client.SignInAsync(api, tenantAdmin, _ct);
        using var buses = await client.GetWithAsync("/admin/buses?lineId=00000000-0000-0000-0000-000000000105", _ct, cookies);
        Assert.Equal(HttpStatusCode.OK, buses.StatusCode);

        var platformAdmin = tenantAdmin with { Email = DevelopmentSeeder.PlatformAdminEmail, TenantId = null };
        var platformCookies = await client.SignInAsync(api, platformAdmin, _ct);
        using var tenants = await client.GetWithAsync($"/platform/tenants/{DevelopmentSeeder.TenantId}", _ct, platformCookies);
        Assert.Equal(HttpStatusCode.OK, tenants.StatusCode);

        var operatorStart = await client.StartLoginAsync(tenantAdmin with { Email = DevelopmentSeeder.TenantOperatorEmail }, _ct);
        Assert.Equal(LoginStatus.MfaSetupRequired, operatorStart.Status);
    }

    [Fact]
    public async Task Seed_OutsideDevelopment_FailsWithoutTouchingTheDatabase()
    {
        var errors = new StringWriter();

        var exitCode = await SeedCommand.RunAsync(CreateBuilder("Production"), TextWriter.Null, errors);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("solo se puede ejecutar en Development", errors.ToString(), StringComparison.Ordinal);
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
        });
        builder.Services.AddTenancyAndPersistence();
        builder.Services.AddIdentityInfrastructure();
        builder.Services.Configure<TotpEncryptionOptions>(options => options.TotpEncryptionKey = TestKeys.TotpEncryptionKey);
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        builder.Services.AddPlatformAdministration();
        return builder;
    }

    [GeneratedRegex("TOTP ([A-Z2-7]+)")]
    private static partial Regex TotpSecretPattern();
}
