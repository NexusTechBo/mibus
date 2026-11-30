using System.Reflection;
using MiBus.Application;
using MiBus.Domain;

namespace MiBus.UnitTests.Architecture;

/// <summary>
/// Verifica por reflexión que las capas internas no dependan de las externas.
/// El compilador solo emite referencias a ensamblados realmente usados, así que
/// estas pruebas fallan en cuanto alguien usa un tipo prohibido.
/// </summary>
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
    ];

    [Fact]
    public void Domain_DoesNotReferenceOuterLayersOrPersistence()
    {
        var offending = FindReferences(typeof(DomainAssemblyMarker).Assembly, ForbiddenForDomain);

        Assert.Empty(offending);
    }

    [Fact]
    public void Application_DoesNotReferenceInfrastructure()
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
