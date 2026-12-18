using MiBus.Api.Auth;
using MiBus.Api.Bootstrap;
using MiBus.Api.Identity;
using MiBus.Api.Seeding;
using MiBus.Api.Tenancy;
using MiBus.Api.Tracking;
using MiBus.Application;
using MiBus.Application.Identity;
using MiBus.Application.Platform;
using MiBus.Application.Platform.Seeding;
using MiBus.Application.Public;
using MiBus.Infrastructure.Geography;
using MiBus.Infrastructure.Identity;
using MiBus.Infrastructure.Reports;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Administration;

public sealed class LoadSeedTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task SeedLoad_IsIdempotent_AndDevDriverTokenAll_PairsEachDriverWithABus()
    {
        var errors = new StringWriter();
        var first = new StringWriter();
        var tokensPath = Path.Combine(Path.GetTempPath(), $"mibus-tokens-{Guid.NewGuid():N}.txt");

        Assert.Equal(0, await LoadSeedCommand.RunAsync(CreateBuilder(), ["seed-load", "--buses", "3"], first, errors));
        Assert.Equal(0, await LoadSeedCommand.RunAsync(CreateBuilder(), ["seed-load", "--buses", "3"], new StringWriter(), errors));
        var tokenExit = await DevDriverTokenCommand.RunAsync(
            CreateBuilder(),
            ["dev-driver-token", "--tenant", LoadSeeder.TenantSlug, "--all", "--hours", "2", "--out", tokensPath],
            new StringWriter(),
            errors);
        var lines = await File.ReadAllLinesAsync(tokensPath, _ct);
        File.Delete(tokensPath);

        Assert.True(tokenExit == 0, errors.ToString());
        Assert.Contains(LoadSeeder.TenantSlug, first.ToString(), StringComparison.Ordinal);
        Assert.Equal(3L, await database.AdminScalarAsync<long>("SELECT count(*) FROM buses WHERE tenant_id = @id", LoadSeeder.TenantId, _ct));
        Assert.Equal(3L, await database.AdminScalarAsync<long>("SELECT count(*) FROM drivers WHERE tenant_id = @id", LoadSeeder.TenantId, _ct));
        Assert.Equal(2L, await database.AdminScalarAsync<long>(
            "SELECT count(*) FROM routes WHERE tenant_id = @id AND status = 'Published'", LoadSeeder.TenantId, _ct));
        Assert.Equal(3, lines.Length);
        var fields = lines.Select(line => line.Split(';')).ToList();
        Assert.Equal([LoadSeeder.Ci(1), LoadSeeder.Ci(2), LoadSeeder.Ci(3)], fields.Select(f => f[0]));
        Assert.Equal(3, fields.Select(f => Guid.Parse(f[1])).Distinct().Count());
        Assert.All(fields, f => Assert.Equal(3, f[2].Split('.').Length));
    }

    [Theory]
    [InlineData("seed-load", "--buses", "0")]
    [InlineData("seed-load", "--buses", "2001")]
    [InlineData("seed-load", "--lines", "2")]
    public void SeedLoad_RejectsInvalidArguments(params string[] args) => Assert.False(LoadSeedCommand.TryParse(args, out _));

    private WebApplicationBuilder CreateBuilder()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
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
        builder.Services.AddGeography();
        builder.Services.AddCentralAdministration();
        builder.Services.AddOperationsReports();
        builder.Services.AddTracking(builder.Environment, builder.Configuration);
        builder.Services.AddPublicInformation();
        builder.Services.AddIdentityInfrastructure();
        builder.Services.Configure<TotpEncryptionOptions>(options => options.TotpEncryptionKey = TestKeys.TotpEncryptionKey);
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        builder.Services.AddScoped<ICurrentDriver, HttpCurrentDriver>();
        builder.Services.AddPlatformAdministration();
        return builder;
    }
}
