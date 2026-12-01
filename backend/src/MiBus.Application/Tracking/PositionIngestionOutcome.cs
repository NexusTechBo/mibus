using System.Diagnostics.CodeAnalysis;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public sealed class PositionIngestionOutcome
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    private PositionIngestionOutcome(PositionBatchResult? result, IReadOnlyDictionary<string, string[]> errors)
    {
        Result = result;
        Errors = errors;
    }

    public PositionBatchResult? Result { get; }

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    [MemberNotNullWhen(true, nameof(Result))]
    public bool IsValid => Result is not null;

    public static PositionIngestionOutcome Success(PositionBatchResult result) => new(result, NoErrors);

    public static PositionIngestionOutcome Invalid(IReadOnlyDictionary<string, string[]> errors) => new(null, errors);
}
