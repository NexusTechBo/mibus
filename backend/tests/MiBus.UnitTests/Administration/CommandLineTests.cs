using MiBus.Api.Bootstrap;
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
}
