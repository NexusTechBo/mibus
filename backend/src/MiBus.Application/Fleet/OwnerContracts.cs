using System.ComponentModel;
using FluentValidation;
using MiBus.Application.Persistence;
using MiBus.Domain.Fleet;

namespace MiBus.Application.Fleet;

public sealed record OwnerResponse(
    Guid Id,
    string FullName,
    string? Ci,
    string? Phone,
    int BusCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public sealed record OwnerBusSummary(
    Guid Id,
    Guid LineId,
    string LineCode,
    string Plate,
    string InternalNumber,
    BusStatus Status);

public sealed record OwnerDetailResponse(
    Guid Id,
    string FullName,
    string? Ci,
    string? Phone,
    IReadOnlyList<OwnerBusSummary> Buses,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description(ConcurrencyToken.Description)] uint Version);

public interface IOwnerFields
{
    string FullName { get; }

    string? Ci { get; }

    string? Phone { get; }
}

public sealed record SaveOwnerRequest(string FullName, string? Ci = null, string? Phone = null) : IOwnerFields;

public sealed record UpdateOwnerRequest(
    string FullName,
    [property: Description("La version que devolvió el GET del propietario.")] uint Version,
    string? Ci = null,
    string? Phone = null) : IOwnerFields;

public abstract class OwnerFieldsValidator<T> : AbstractValidator<T>
    where T : IOwnerFields
{
    protected OwnerFieldsValidator()
    {
        RuleFor(r => r.FullName).PersonName("el nombre del propietario", Owner.FullNameMaxLength);
        RuleFor(r => r.Ci!).Ci().When(r => !string.IsNullOrWhiteSpace(r.Ci));
        RuleFor(r => r.Phone!).Phone().When(r => !string.IsNullOrWhiteSpace(r.Phone));
    }
}

public sealed class SaveOwnerRequestValidator : OwnerFieldsValidator<SaveOwnerRequest>;

public sealed class UpdateOwnerRequestValidator : OwnerFieldsValidator<UpdateOwnerRequest>
{
    public UpdateOwnerRequestValidator()
    {
        RuleFor(r => r.Version).VersionRequired();
    }
}
