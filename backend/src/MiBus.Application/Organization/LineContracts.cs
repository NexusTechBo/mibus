using FluentValidation;
using MiBus.Domain.Tenancy;

namespace MiBus.Application.Organization;

public sealed record LineResponse(
    Guid Id,
    string Code,
    string Name,
    string Color,
    bool Active,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateLineRequest(string Code, string Name, string Color);

public sealed record UpdateLineRequest(string Code, string Name, string Color, bool Active);

public sealed class CreateLineRequestValidator : AbstractValidator<CreateLineRequest>
{
    public CreateLineRequestValidator()
    {
        RuleFor(r => r.Code).LineCode();
        RuleFor(r => r.Name).LineName();
        RuleFor(r => r.Color).LineColor();
    }
}

public sealed class UpdateLineRequestValidator : AbstractValidator<UpdateLineRequest>
{
    public UpdateLineRequestValidator()
    {
        RuleFor(r => r.Code).LineCode();
        RuleFor(r => r.Name).LineName();
        RuleFor(r => r.Color).LineColor();
    }
}

internal static class LineRules
{
    public static IRuleBuilderOptions<T, string> LineCode<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese el código de la línea.")
            .MaximumLength(Line.CodeMaxLength * 2).WithMessage($"El código de la línea no puede tener más de {Line.CodeMaxLength} caracteres.");

    public static IRuleBuilderOptions<T, string> LineName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese el nombre de la línea.")
            .MaximumLength(Line.NameMaxLength).WithMessage($"El nombre de la línea no puede tener más de {Line.NameMaxLength} caracteres.");

    public static IRuleBuilderOptions<T, string> LineColor<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Ingrese el color de la línea.")
            .Matches("^\\s*#?[0-9A-Fa-f]{6}\\s*$").WithMessage("El color debe tener el formato #RRGGBB.");
}
