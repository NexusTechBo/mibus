using FluentValidation;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public sealed class PositionBatchValidator : AbstractValidator<PositionBatch>
{
    public const int MaxPositions = 500;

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

        RuleForEach(batch => batch.Positions)
            .Where(position => position is not null)
            .ChildRules(position => position.RuleFor(p => p.RecordedAt)
                .NotEqual(default(DateTimeOffset))
                .WithMessage("La fecha de la posición (recordedAt) es obligatoria.")
                .OverridePropertyName("recordedAt"))
            .OverridePropertyName("positions");
    }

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
