using MiBus.Api.Bootstrap;
using MiBus.Api.Seeding;
using Microsoft.Extensions.Configuration;

namespace MiBus.UnitTests.Administration;

public sealed class CommandLineTests
{
    [Fact]
    public void CreatePlatformAdmin_ParsesEmailAndName()
    {
        Assert.True(CreatePlatformAdminCommand.TryParse(
            ["create-platform-admin", "--email", "root@mibus.bo", "--name", "Ana Rojas"], out var email, out var name));

        Assert.Equal(("root@mibus.bo", "Ana Rojas"), (email, name));
    }

    [Theory]
    [InlineData("create-platform-admin")]
    [InlineData("create-platform-admin", "--email", "root@mibus.bo")]
    [InlineData("create-platform-admin", "--email", "root@mibus.bo", "--name")]
    [InlineData("create-platform-admin", "--email", "root@mibus.bo", "--role", "x")]
    [InlineData("create-platform-admin", "--email", " ", "--name", "Ana")]
    public void CreatePlatformAdmin_RejectsIncompleteArguments(params string[] args) =>
        Assert.False(CreatePlatformAdminCommand.TryParse(args, out _, out _));

    [Theory]
    [InlineData("Host=localhost;Database=mibus", true)]
    [InlineData("Host=127.0.0.1:5432;Database=mibus", true)]
    [InlineData("Host=::1;Database=mibus", true)]
    [InlineData("Host=host.docker.internal;Database=mibus", true)]
    [InlineData("Host=LOCALHOST,127.0.0.1;Database=mibus", true)]
    [InlineData("Host=db.mibus.bo;Database=mibus", false)]
    [InlineData("Host=localhost,10.0.0.5;Database=mibus", false)]
    [InlineData("Host=mibus.cluster.sa-east-1.rds.amazonaws.com;Database=mibus", false)]
    public void NonLocalHosts_OnlyAcceptsLocalDatabases(string connectionString, bool local)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:App"] = connectionString })
            .Build();

        Assert.Equal(local, CommandConnections.NonLocalHosts(configuration, "App", "Platform").Count == 0);
    }

    [Fact]
    public void DevDriverToken_ParsesCiTenantAndHours_WithDefaults()
    {
        Assert.True(DevDriverTokenCommand.TryParse(["dev-driver-token", "--ci", "7000001"], out var request));
        Assert.Equal(new DevDriverTokenRequest("7000001", "central-prueba", 72, false, null), request);

        Assert.True(DevDriverTokenCommand.TryParse(
            ["dev-driver-token", "--tenant", "otra", "--hours", "720", "--ci", "123"], out request));
        Assert.Equal(new DevDriverTokenRequest("123", "otra", 720, false, null), request);
    }

    [Fact]
    public void DevDriverToken_ParsesAllWithOutputFile()
    {
        Assert.True(DevDriverTokenCommand.TryParse(
            ["dev-driver-token", "--tenant", "central-carga", "--all", "--hours", "2", "--out", "tokens.txt"], out var request));

        Assert.Equal(new DevDriverTokenRequest(null, "central-carga", 2, true, "tokens.txt"), request);
    }

    [Theory]
    [InlineData("dev-driver-token")]
    [InlineData("dev-driver-token", "--ci")]
    [InlineData("dev-driver-token", "--ci", " ")]
    [InlineData("dev-driver-token", "--ci", "1", "--hours", "0")]
    [InlineData("dev-driver-token", "--ci", "1", "--hours", "721")]
    [InlineData("dev-driver-token", "--ci", "1", "--hours", "-5")]
    [InlineData("dev-driver-token", "--ci", "1", "--bus", "12")]
    [InlineData("dev-driver-token", "--all")]
    [InlineData("dev-driver-token", "--all", "--ci", "1", "--out", "tokens.txt")]
    [InlineData("dev-driver-token", "--ci", "1", "--out", "tokens.txt")]
    public void DevDriverToken_RejectsInvalidArguments(params string[] args) =>
        Assert.False(DevDriverTokenCommand.TryParse(args, out _));

    [Theory]
    [InlineData(14, "seed-history")]
    [InlineData(3, "seed-history", "--days", "3")]
    [InlineData(92, "seed-history", "--days", "92")]
    public void SeedHistory_ParsesTheDays_WithFourteenByDefault(int expected, params string[] args)
    {
        Assert.True(HistorySeedCommand.TryParse(args, out var days));
        Assert.Equal(expected, days);
    }

    [Theory]
    [InlineData("seed-history", "--days")]
    [InlineData("seed-history", "--days", "0")]
    [InlineData("seed-history", "--days", "93")]
    [InlineData("seed-history", "--days", "-1")]
    [InlineData("seed-history", "--weeks", "2")]
    public void SeedHistory_RejectsInvalidDays(params string[] args) =>
        Assert.False(HistorySeedCommand.TryParse(args, out _));
}
