using System.Diagnostics.CodeAnalysis;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

/// <summary>Resultado de <see cref="IPositionIngestionService.IngestAsync"/>: confirmación o errores de validación.</summary>
public sealed class PositionIngestionOutcome
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    private PositionIngestionOutcome(PositionBatchResult? result, IReadOnlyDictionary<string, string[]> errors)
    {
        Result = result;
        Errors = errors;
    }

    /// <summary>Confirmación del lote; <see langword="null"/> si el lote era inválido.</summary>
    public PositionBatchResult? Result { get; }

    /// <summary>Errores de validación por propiedad (vacío si el lote era válido).</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    /// <summary>Indica si el lote era válido y se procesó.</summary>
    [MemberNotNullWhen(true, nameof(Result))]
    public bool IsValid => Result is not null;

    /// <summary>Crea un resultado exitoso.</summary>
    /// <param name="result">Confirmación del lote.</param>
    public static PositionIngestionOutcome Success(PositionBatchResult result) => new(result, NoErrors);

    /// <summary>Crea un resultado de lote inválido.</summary>
    /// <param name="errors">Errores de validación por propiedad.</param>
    public static PositionIngestionOutcome Invalid(IReadOnlyDictionary<string, string[]> errors) => new(null, errors);
}
