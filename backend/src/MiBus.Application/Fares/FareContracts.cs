using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Persistence;
using MiBus.Domain.Fares;

namespace MiBus.Application.Fares;

public sealed record CreateFareTableRequest(Guid LineId, Guid? CopyFromId = null);

public sealed record FareCategoryInput(PassengerCategory Category, FareCalculation Calculation, int? DiscountPercent = null);

[Description(
    "Monto de un tramo para una categoría, en centavos (300 = Bs 3,00). El tramo es simétrico: A ↔ B es el mismo que B ↔ A. " +
    "amountCents null = por definir. Las categorías con DiscountPercent no llevan montos: se calculan al publicar.")]
public sealed record FareRuleInput(Guid OriginZoneId, Guid DestinationZoneId, PassengerCategory Category, int? AmountCents = null);

public sealed record UpdateFareTableRequest(
    IReadOnlyList<FareCategoryInput> Categories,
    IReadOnlyList<FareRuleInput> Rules,
    [property: Description(ConcurrencyToken.Description)] uint RowVersion,
    DateTimeOffset? EffectiveFrom = null);

public sealed record PublishFareTableRequest([property: Description(ConcurrencyToken.Description)] uint RowVersion);

public sealed record FareCategoryResponse(PassengerCategory Category, FareCalculation Calculation, int? DiscountPercent);

public sealed record FareRuleResponse(
    Guid OriginZoneId,
    string OriginZoneName,
    Guid DestinationZoneId,
    string DestinationZoneName,
    PassengerCategory Category,
    int? AmountCents);

[Description("Advertencia que no impide guardar ni publicar la tarifa. code: zone-off-route | no-published-routes.")]
public sealed record FareWarning(string Code, string Message);

[Description(
    "Versión de la tarifa de una línea. state: Draft (borrador), Current (vigente), Scheduled (programada), " +
    "Superseded (reemplazada) o Archived (programada retirada). effectiveUntil sale de la versión siguiente.")]
public sealed record FareTableSummaryResponse(
    Guid Id,
    Guid LineId,
    string LineCode,
    int Version,
    FareTableStatus Status,
    FareTableState State,
    DateTimeOffset? EffectiveFrom,
    DateTimeOffset? EffectiveUntil,
    int SegmentCount,
    string? PublishedByName,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record FareTableResponse(
    Guid Id,
    Guid LineId,
    string LineCode,
    int Version,
    FareTableStatus Status,
    FareTableState State,
    DateTimeOffset? EffectiveFrom,
    DateTimeOffset? EffectiveUntil,
    IReadOnlyList<FareCategoryResponse> Categories,
    IReadOnlyList<FareRuleResponse> Rules,
    IReadOnlyList<FareWarning> Warnings,
    Guid? PublishedBy,
    string? PublishedByName,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint RowVersion);

public sealed record PublishFareTableResponse(FareTableResponse FareTable, IReadOnlyList<FareWarning> Warnings);

public sealed class CreateFareTableRequestValidator : AbstractValidator<CreateFareTableRequest>
{
    public CreateFareTableRequestValidator()
    {
        RuleFor(r => r.LineId).NotEmpty().WithMessage("Seleccione la línea de la tarifa.");
        RuleFor(r => r.CopyFromId).NotEqual(Guid.Empty).WithMessage("La tarifa a copiar no es válida.");
    }
}

public sealed class UpdateFareTableRequestValidator : AbstractValidator<UpdateFareTableRequest>
{
    public UpdateFareTableRequestValidator()
    {
        RuleFor(r => r.RowVersion).VersionRequired();
        RuleFor(r => r.Categories)
            .NotNull().WithMessage("Envíe la configuración de las categorías.")
            .Must(categories => categories is null || categories.OfType<FareCategoryInput>().Select(c => c.Category).Distinct().Count() == categories.OfType<FareCategoryInput>().Count())
            .WithMessage("Cada categoría puede aparecer una sola vez.");
        RuleForEach(r => r.Categories)
            .NotNull().WithMessage("Cada categoría debe tener su configuración.")
            .SetValidator(new FareCategoryInputValidator());
        RuleFor(r => r.Rules)
            .NotNull().WithMessage("Envíe los montos de los tramos.")
            .Must(rules => rules is null || rules.Count <= FareTable.MaxRules)
            .WithMessage($"Una tarifa puede tener como máximo {FareTable.MaxRules} montos.");
        RuleForEach(r => r.Rules)
            .NotNull().WithMessage("Cada monto debe indicar su tramo y su categoría.")
            .SetValidator(new FareRuleInputValidator());
        RuleFor(r => r)
            .Must(HaveNoRepeatedSegments)
            .OverridePropertyName("rules")
            .WithMessage("Hay tramos repetidos para la misma categoría. El tramo A ↔ B es el mismo que B ↔ A.")
            .Must(HaveNoAmountsForDiscountCategories)
            .OverridePropertyName("rules")
            .WithMessage("Las categorías con descuento se calculan al publicar: no envíe montos para ellas.");
    }

    private static bool HaveNoRepeatedSegments(UpdateFareTableRequest request)
    {
        if (request.Rules is null)
        {
            return true;
        }

        var keys = request.Rules
            .Where(rule => rule is not null && rule.OriginZoneId != Guid.Empty && rule.DestinationZoneId != Guid.Empty)
            .Select(rule => (FareSegment.Between(rule.OriginZoneId, rule.DestinationZoneId), rule.Category))
            .ToList();
        return keys.Distinct().Count() == keys.Count;
    }

    private static bool HaveNoAmountsForDiscountCategories(UpdateFareTableRequest request)
    {
        if (request.Rules is null || request.Categories is null)
        {
            return true;
        }

        var discounted = request.Categories
            .Where(category => category?.Calculation == FareCalculation.DiscountPercent)
            .Select(category => category.Category)
            .ToHashSet();
        return !request.Rules.Any(rule => rule is not null && rule.AmountCents is not null && discounted.Contains(rule.Category));
    }
}

public sealed class PublishFareTableRequestValidator : AbstractValidator<PublishFareTableRequest>
{
    public PublishFareTableRequestValidator()
    {
        RuleFor(r => r.RowVersion).VersionRequired();
    }
}

public sealed class FareCategoryInputValidator : AbstractValidator<FareCategoryInput>
{
    public FareCategoryInputValidator()
    {
        RuleFor(c => c.Category).IsInEnum().WithMessage("La categoría no es válida.");
        RuleFor(c => c.Calculation).IsInEnum().WithMessage("La forma de cálculo no es válida.");
        RuleFor(c => c.Calculation)
            .Equal(FareCalculation.FixedAmount)
            .When(c => c.Category == PassengerCategory.General)
            .WithMessage("La tarifa general siempre es un monto fijo por tramo.");
        RuleFor(c => c.DiscountPercent)
            .Null()
            .When(c => c.Calculation == FareCalculation.FixedAmount)
            .WithMessage("Una categoría con monto fijo no lleva porcentaje de descuento.");
        RuleFor(c => c.DiscountPercent)
            .InclusiveBetween(FareTable.MinDiscountPercent, FareTable.MaxDiscountPercent)
            .WithMessage($"El descuento debe estar entre {FareTable.MinDiscountPercent} % y {FareTable.MaxDiscountPercent} %.");
    }
}

public sealed class FareRuleInputValidator : AbstractValidator<FareRuleInput>
{
    public FareRuleInputValidator()
    {
        RuleFor(r => r.OriginZoneId).NotEmpty().WithMessage("Seleccione la zona de origen del tramo.");
        RuleFor(r => r.DestinationZoneId).NotEmpty().WithMessage("Seleccione la zona de destino del tramo.");
        RuleFor(r => r.Category).IsInEnum().WithMessage("La categoría no es válida.");
        RuleFor(r => r.AmountCents)
            .InclusiveBetween(1, FareTable.MaxAmountCents)
            .WithMessage($"El monto debe ser mayor a cero y de hasta {FareTable.MaxAmountCents} centavos (Bs {FareTable.MaxAmountCents / 100}).");
    }
}
