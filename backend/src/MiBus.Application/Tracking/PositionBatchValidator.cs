using FluentValidation;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

/// <summary>
/// Valida solo la estructura de un <see cref="PositionBatch"/> (vacío, más de 500, sessionId vacío,
/// seq decreciente); un lote inválido se rechaza completo (400). Las reglas por posición no invalidan el lote:
/// <see cref="PositionIngestionService"/> rechaza (y cuenta) las posiciones con fecha futura, coordenadas
/// fuera de rango o mala precisión, y descarta un <c>speedKmh</c> o <c>heading</c> fuera de rango.
/// </summary>
public sealed class PositionBatchValidator : AbstractValidator<PositionBatch>
{
    /// <summary>Máximo de posiciones por lote.</summary>
    public const int MaxPositions = 500;

    /// <summary>Crea el validador con las reglas del lote.</summary>
    public PositionBatchValidator()
    {
        RuleFor(batch => batch.SessionId)
            .NotEmpty()
            .WithMessage("El identificador de sesión (sessionId) es obligatorio.")
            .OverridePropertyName("sessionId");

        RuleFor(batch => batch.Positions)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("El lote debe incluir la lista de posiciones.")
            .Must(positions => positions.Count is >= 1 and <= MaxPositions)
            .WithMessage($"El lote debe tener entre 1 y {MaxPositions} posiciones.")
            .Must(BeOrderedBySeq)
            .WithMessage("Las posiciones deben estar ordenadas por seq de menor a mayor.")
            .OverridePropertyName("positions");

        RuleForEach(batch => batch.Positions)
            .NotNull()
            .WithMessage("La posición no puede ser nula.")
            .OverridePropertyName("positions");

        // Red de seguridad: con RespectRequiredConstructorParameters un recordedAt ausente ya no deserializa,
        // pero un valor por defecto (0001-01-01) nunca es una posición real.
        RuleForEach(batch => batch.Positions)
            .Where(position => position is not null)
            .ChildRules(position => position.RuleFor(p => p.RecordedAt)
                .NotEqual(default(DateTimeOffset))
                .WithMessage("La fecha de la posición (recordedAt) es obligatoria.")
                .OverridePropertyName("recordedAt"))
            .OverridePropertyName("positions");
    }

    // Se permiten seq iguales consecutivos: el segundo se cuenta como duplicado, no invalida el lote.
    private static bool BeOrderedBySeq(IReadOnlyList<PositionDto> positions)
    {
        for (var i = 1; i < positions.Count; i++)
        {
            var previous = positions[i - 1];
            var current = positions[i];
            if (previous is not null && current is not null && current.Seq < previous.Seq)
            {
                return false;
            }
        }

        return true;
    }
}
