using System.Reflection;
using MiBus.Application;
using MiBus.Application.Platform;
using MiBus.Domain;
using MiBus.Infrastructure;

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
    ];

    private static readonly string[] NamespacesAllowedToUsePlatformDb =
    [
        "MiBus.Application.Identity",
        "MiBus.Application.Platform",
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

    [Fact]
    public void OnlyIdentityAndPlatformFeatures_DependOnThePlatformDbContext()
    {
        Assembly[] assemblies =
        [
            typeof(ApplicationAssemblyMarker).Assembly,
            typeof(InfrastructureAssemblyMarker).Assembly,
        ];

        var offending = assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => typeof(IPlatformDbContext).IsAssignableFrom(parameter.ParameterType)))
            .Where(type => !NamespacesAllowedToUsePlatformDb.Any(allowed =>
                type.Namespace == allowed || (type.Namespace?.StartsWith(allowed + ".", StringComparison.Ordinal) ?? false)))
            .Select(type => type.FullName)
            .ToList();

        Assert.Empty(offending);
    }

    private static List<string> FindReferences(Assembly assembly, string[] forbiddenPrefixes) =>
        [.. assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => forbiddenPrefixes.Any(prefix =>
                name.Equals(prefix, StringComparison.Ordinal)
                || name.StartsWith(prefix + ".", StringComparison.Ordinal)))];
}
