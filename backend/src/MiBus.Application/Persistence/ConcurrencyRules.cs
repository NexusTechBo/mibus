using FluentValidation;

namespace MiBus.Application.Persistence;

public static class ConcurrencyRules
{
    public static IRuleBuilderOptions<T, uint> VersionRequired<T>(this IRuleBuilder<T, uint> rule) =>
        rule.NotEqual(0u).WithMessage("Falta la versión del registro. Vuelva a cargarlo e intente de nuevo.");
}
