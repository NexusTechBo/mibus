using MiBus.Infrastructure.Persistence;
using MiBus.Infrastructure.Persistence.DesignTime;
using Npgsql;

namespace MiBus.UnitTests.Persistence;

public sealed class MiBusDataSourcesTests
{
    private const string Valid = "Host=localhost;Database=mibus;Username=mibus_app;Password=x";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutConnectionString_Throws(string? connectionString)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            MiBusDataSources.Create(connectionString, "App", MiBusDataSources.AppApplicationName));

        Assert.Contains("ConnectionStrings:App", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_WithNoResetOnClose_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            MiBusDataSources.Create(Valid + ";No Reset On Close=true", "App", MiBusDataSources.AppApplicationName));

        Assert.Contains("No Reset On Close", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(";Multiplexing=true")]
    [InlineData(";multiplexing=True")]
    [InlineData(";Multiplexing=1")]
    public void Create_WithMultiplexing_Throws(string option)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            MiBusDataSources.Create(Valid + option, "App", MiBusDataSources.AppApplicationName));

        Assert.Contains("Multiplexing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DesignTimeFactory_WithoutMigratorVariable_ExplainsHowToDefineIt()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            MiBusDbContextFactory.ResolveConnectionString(_ => null));

        Assert.Contains("ConnectionStrings__Migrator", error.Message, StringComparison.Ordinal);
        Assert.Contains("mibus_migrator", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("mibus_migrator_dev", error.Message, StringComparison.Ordinal);
        Assert.Equal("Host=x", MiBusDbContextFactory.ResolveConnectionString(_ => "Host=x"));
    }

    [Theory]
    [InlineData(";No Reset On Close=true", "No Reset On Close")]
    [InlineData(";Multiplexing=true", "Multiplexing")]
    public void Create_PublicSourceWithUnsafePooling_Throws(string option, string expected)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            MiBusDataSources.Create(Valid + option, MiBusDataSources.PublicKey, MiBusDataSources.PublicApplicationName));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.Contains("Public", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_ForcesTheApplicationName()
    {
        using var dataSource = MiBusDataSources.Create(
            Valid + ";Application Name=other",
            "Platform",
            MiBusDataSources.PlatformApplicationName);

        var settings = new NpgsqlConnectionStringBuilder(dataSource.ConnectionString);
        Assert.Equal("mibus-platform", settings.ApplicationName);
        Assert.False(settings.NoResetOnClose);
        using var publicSource = MiBusDataSources.Create(Valid, MiBusDataSources.PublicKey, MiBusDataSources.PublicApplicationName);
        Assert.Equal("mibus-public", new NpgsqlConnectionStringBuilder(publicSource.ConnectionString).ApplicationName);
    }
}
