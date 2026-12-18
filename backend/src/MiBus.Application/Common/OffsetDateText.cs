using System.Text.RegularExpressions;

namespace MiBus.Application.Common;

public static partial class OffsetDateText
{
    public static bool IsMissingOrHasOffset(string? text) => text is null || OffsetDateTime().IsMatch(text.Trim());

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}(:?\d{2})?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OffsetDateTime();
}
