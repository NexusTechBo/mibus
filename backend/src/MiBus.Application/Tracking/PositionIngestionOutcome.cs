using System.Diagnostics.CodeAnalysis;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public sealed class PositionIngestionOutcome
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    private PositionIngestionOutcome(PositionBatchResult? result, IReadOnlyDictionary<string, string[]> errors, bool noActiveShift)
    {
        Result = result;
        Errors = errors;
        NoActiveShift = noActiveShift;
    }

    public PositionBatchResult? Result { get; }

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public bool NoActiveShift { get; }

    [MemberNotNullWhen(true, nameof(Result))]
    public bool IsValid => Result is not null;

    public static PositionIngestionOutcome Success(PositionBatchResult result) => new(result, NoErrors, noActiveShift: false);

    public static PositionIngestionOutcome Invalid(IReadOnlyDictionary<string, string[]> errors) => new(null, errors, noActiveShift: false);

    public static PositionIngestionOutcome WithoutActiveShift() => new(null, NoErrors, noActiveShift: true);
}
