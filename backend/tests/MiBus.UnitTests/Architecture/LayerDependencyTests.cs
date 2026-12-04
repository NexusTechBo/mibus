using System.Reflection;
using MiBus.Application;
using MiBus.Domain;

namespace MiBus.UnitTests.Architecture;

public sealed class LayerDependencyTests
{
    private static readonly string[] ForbiddenForDomain =
    [
        "MiBus.Application",
        "MiBus.Infrastructure",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
    ];

    private static readonly string[] ForbiddenForApplication =
    [
        "MiBus.Infrastructure",
        "Npgsql",
        "Microsoft.EntityFrameworkCore.Relational",
        "StackExchange.Redis",
    ];

    [Fact]
    public void Domain_DoesNotReferenceOuterLayersOrPersistence()
    {
        var offending = FindReferences(typeof(DomainAssemblyMarker).Assembly, ForbiddenForDomain);

        Assert.Empty(offending);
    }

    [Fact]
    public void Application_DoesNotReferenceInfrastructureOrProvider()
    {
        var offending = FindReferences(typeof(ApplicationAssemblyMarker).Assembly, ForbiddenForApplication);

        Assert.Empty(offending);
    }

    private static List<string> FindReferences(Assembly assembly, string[] forbiddenPrefixes) =>
        [.. assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => forbiddenPrefixes.Any(prefix =>
                name.Equals(prefix, StringComparison.Ordinal)
                || name.StartsWith(prefix + ".", StringComparison.Ordinal)))];
}
