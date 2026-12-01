using MiBus.Infrastructure.Persistence;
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
    }
}
