using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using MiBus.Api.Bootstrap;
using MiBus.Api.Identity;
using MiBus.Api.Seeding;
using MiBus.Api.Tenancy;
using MiBus.Api.Tracking;
using MiBus.Application;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Application.Platform.Seeding;
using MiBus.Application.Public;
using MiBus.Application.Reports;
using MiBus.Domain;
using MiBus.Infrastructure.Geography;
using MiBus.Infrastructure.Identity;
using MiBus.Infrastructure.Reports;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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

    private const string HistoryCountsSql = """
        SELECT (SELECT count(*) FROM shifts WHERE tenant_id = @id)
            || '|' || (SELECT count(*) FROM trips WHERE tenant_id = @id AND measured_at IS NULL)
            || '|' || (SELECT count(*) FROM alerts WHERE tenant_id = @id AND closed_at IS NULL)
            || '|' || (SELECT count(*) FROM trips WHERE tenant_id = @id)
            || '|' || (SELECT count(*) FROM alerts WHERE tenant_id = @id)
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

        Assert.Contains("Rutas de ida y vuelta de la línea 105 publicadas", first.ToString(), StringComparison.Ordinal);
        Assert.Contains("ya tenía rutas", second.ToString(), StringComparison.Ordinal);
        Assert.Equal("Inbound:1:Published:5,Outbound:1:Published:6", await database.AdminScalarAsync<string>(
            "SELECT string_agg(direction || ':' || version || ':' || status || ':' || " +
            "(SELECT count(*) FROM route_landmarks l WHERE l.route_id = r.id), ',' ORDER BY direction) FROM routes r WHERE line_id = @id",
            DevelopmentSeeder.LineId,
            _ct));
        Assert.Equal(2L, await database.AdminScalarAsync<long>(
            "SELECT count(*) FROM audit_logs WHERE action = 'route.published' AND actor_type = 'System' AND tenant_id = @id",
            DevelopmentSeeder.TenantId,
            _ct));

        var nearby = await client.GetFromJsonAsync<List<PublicLineSummaryResponse>>("/public/lines?lat=-17.3935&lng=-66.1570", IdentitySeed.Json, _ct);
        var line105 = Assert.Single(nearby!, l => l.Id == DevelopmentSeeder.LineId);
        Assert.Equal(("105", DevelopmentSeeder.TenantName), (line105.Code, line105.CentralName));
        Assert.Equal([Direction.Outbound, Direction.Inbound], line105.Directions.Select(d => d.Direction));
        Assert.All(line105.Directions, d => Assert.InRange(d.DistanceM!.Value, 0, 150));
        var detail = await client.GetFromJsonAsync<PublicLineDetailResponse>($"/public/lines/{DevelopmentSeeder.LineId}", IdentitySeed.Json, _ct);
        Assert.Equal([6, 5], detail!.Routes.Select(r => r.Landmarks.Count));
        Assert.Equal("Plaza Cala Cala", detail.Routes[0].Landmarks[0].Name);
        Assert.Equal("La Cancha", detail.Routes[1].Landmarks[0].Name);

        Assert.Contains("Zonas Cochabamba (Cercado) y Quillacollo creadas", first.ToString(), StringComparison.Ordinal);
        Assert.Contains("Tarifa de la línea 105 publicada y vigente", first.ToString(), StringComparison.Ordinal);
        Assert.Contains("(zone-off-route)", first.ToString(), StringComparison.Ordinal);
        Assert.Contains("Las zonas de desarrollo ya existían", second.ToString(), StringComparison.Ordinal);
        Assert.Contains("ya tenía tarifas", second.ToString(), StringComparison.Ordinal);
        Assert.Equal("1:Published:6", await database.AdminScalarAsync<string>(
            "SELECT string_agg(version || ':' || status || ':' || (SELECT count(*) FROM fare_rules r WHERE r.fare_table_id = f.id), ',') " +
            "FROM fare_tables f WHERE line_id = @id",
            DevelopmentSeeder.LineId,
            _ct));
        Assert.Equal(2L, await database.AdminScalarAsync<long>("SELECT count(*) FROM zones WHERE tenant_id = @id", DevelopmentSeeder.TenantId, _ct));
        var current = detail.Fares.Current!;
        Assert.Null(detail.Fares.Scheduled);
        Assert.Equal(
            [("Cochabamba (Cercado)", "Cochabamba (Cercado)", 300, (int?)150, (int?)null), ("Cochabamba (Cercado)", "Quillacollo", 450, 230, null)],
            current.Segments.Select(s => (s.OriginZone.Name, s.DestinationZone.Name, s.Amounts.General, s.Amounts.Student, s.Amounts.Senior)));
        var quote = await client.GetFromJsonAsync<PublicFareQuoteResponse>(
            $"/public/lines/{DevelopmentSeeder.LineId}/fare-quote?fromLat=-17.3935&fromLng=-66.1570", IdentitySeed.Json, _ct);
        Assert.Equal(DevelopmentSeeder.CercadoZoneId, quote!.OriginZone!.Id);
        Assert.Equal(2, quote.Segments.Count);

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

        var historyFirst = new StringWriter();
        var historySecond = new StringWriter();
        Assert.Equal(0, await HistorySeedCommand.RunAsync(CreateBuilder("Development"), ["seed-history", "--days", "2"], historyFirst, errors));
        var historyAfterFirst = await database.AdminScalarAsync<string>(HistoryCountsSql, DevelopmentSeeder.TenantId, _ct);
        Assert.Equal(0, await HistorySeedCommand.RunAsync(CreateBuilder("Development"), ["seed-history", "--days", "2"], historySecond, errors));

        Assert.Equal(string.Empty, errors.ToString());
        Assert.Contains("Se agregaron 4 buses", historyFirst.ToString(), StringComparison.Ordinal);
        Assert.Contains(": 0 turnos nuevos con 0 vueltas", historySecond.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Se agregaron", historySecond.ToString(), StringComparison.Ordinal);
        Assert.Equal(historyAfterFirst, await database.AdminScalarAsync<string>(HistoryCountsSql, DevelopmentSeeder.TenantId, _ct));
        Assert.StartsWith("12|0|0|", historyAfterFirst, StringComparison.Ordinal);
        var today = BoliviaTime.Today(TimeProvider.System);
        using var report = await client.GetWithAsync(
            $"/admin/reports/operations?from={today.AddDays(-2):yyyy-MM-dd}&to={today.AddDays(-1):yyyy-MM-dd}", _ct, cookies);
        var operations = await report.ExpectAsync<OperationsReportResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal(6, operations.Totals.Buses);
        Assert.True(operations.Totals.CompletedTrips > operations.Totals.IncompleteTrips);
        Assert.Equal(0, operations.Totals.UnmeasuredTrips);
        Assert.NotEmpty(operations.Headways);
    }

    [Fact]
    public async Task SeedHistory_OutsideDevelopment_FailsWithoutTouchingTheDatabase()
    {
        var errors = new StringWriter();

        var exitCode = await HistorySeedCommand.RunAsync(CreateBuilder("Production"), ["seed-history"], TextWriter.Null, errors);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("solo se puede ejecutar en Development", errors.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_OutsideDevelopment_FailsWithoutTouchingTheDatabase()
    {
        var errors = new StringWriter();

        var exitCode = await SeedCommand.RunAsync(CreateBuilder("Production"), TextWriter.Null, errors);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("solo se puede ejecutar en Development", errors.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seed_AgainstARemoteDatabase_IsRefused()
    {
        var errors = new StringWriter();
        var remote = new NpgsqlConnectionStringBuilder(database.MigratorConnectionString) { Host = "db.mibus.bo" }.ConnectionString;

        var exitCode = await SeedCommand.RunAsync(CreateBuilder("Development", remote), TextWriter.Null, errors);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("db.mibus.bo", errors.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatePlatformAdmin_UsesTheMigratorRole_PrintsATemporaryPassword_AndIsIdempotent()
    {
        var email = $"root{TestData.Unique().ToLowerInvariant()}@mibus.bo";
        string[] args = ["create-platform-admin", "--email", email.ToUpperInvariant(), "--name", "Raíz MiBus"];
        var first = new StringWriter();
        var second = new StringWriter();
        var errors = new StringWriter();

        Assert.Equal(0, await CreatePlatformAdminCommand.RunAsync(CreateBuilder("Production"), args, first, errors));
        Assert.Equal(0, await CreatePlatformAdminCommand.RunAsync(CreateBuilder("Production"), args, second, errors));

        Assert.Equal(string.Empty, errors.ToString());
        var temporaryPassword = TemporaryPasswordPattern().Match(first.ToString()).Groups[1].Value;
        Assert.Equal(16, temporaryPassword.Length);
        Assert.Contains("Ya existe", second.ToString(), StringComparison.Ordinal);
        await using (var command = database.Admin.CreateCommand(
            "SELECT role || '|' || (tenant_id IS NULL) || '|' || must_change_password FROM users WHERE email = @email"))
        {
            command.Parameters.AddWithValue("email", email);
            Assert.Equal("PlatformAdmin|true|true", await command.ExecuteScalarAsync(_ct));
        }

        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        Assert.Equal("PasswordChangeRequired", await client.PanelLoginStatusAsync(email, temporaryPassword, _ct));
    }

    [Fact]
    public async Task CreatePlatformAdmin_WithATenantUserEmail_FailsWithoutChangingIt()
    {
        var tenantUser = await database.CreateTenantAsync(_ct);
        await using var api = new IdentityApiFactory(database);
        var existing = await api.CreateUserAsync(tenantUser.Id, _ct, "TenantOperator");
        var errors = new StringWriter();

        var exitCode = await CreatePlatformAdminCommand.RunAsync(
            CreateBuilder("Production"),
            ["create-platform-admin", "--email", existing.Email, "--name", "Intruso"],
            TextWriter.Null,
            errors);

        Assert.Equal(1, exitCode);
        Assert.Contains("ya está registrado", errors.ToString(), StringComparison.Ordinal);
        Assert.Equal("TenantOperator", await database.AdminScalarAsync<string>("SELECT role FROM users WHERE id = @id", existing.Id, _ct));
    }

    [Fact]
    public async Task CreatePlatformAdmin_WithoutTheMigratorConnection_Fails()
    {
        var builder = CreateBuilder("Production");
        builder.Configuration["ConnectionStrings:Migrator"] = string.Empty;
        var errors = new StringWriter();

        var exitCode = await CreatePlatformAdminCommand.RunAsync(
            builder,
            ["create-platform-admin", "--email", "x@mibus.bo", "--name", "X"],
            TextWriter.Null,
            errors);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("ConnectionStrings__Migrator", errors.ToString(), StringComparison.Ordinal);
    }

    private WebApplicationBuilder CreateBuilder(string environment, string? migratorConnectionString = null)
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
            ["ConnectionStrings:Migrator"] = migratorConnectionString ?? database.MigratorConnectionString,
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

    [GeneratedRegex(@"una sola vez\): (\S+)")]
    private static partial Regex TemporaryPasswordPattern();

    [GeneratedRegex("TOTP ([A-Z2-7]+)")]
    private static partial Regex TotpSecretPattern();
}
