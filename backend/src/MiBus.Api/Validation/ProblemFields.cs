using System.Text.Json;

namespace MiBus.Api.Validation;

internal static class ProblemFields
{
    public static string Name(string propertyName) =>
        string.Join('.', propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
