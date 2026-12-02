using System.Reflection;

namespace MiBus.Api.Auth;

internal static class BuildTimeOpenApi
{
    public static bool IsGeneratingDocument { get; } =
        string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "GetDocument.Insider", StringComparison.Ordinal);
}
