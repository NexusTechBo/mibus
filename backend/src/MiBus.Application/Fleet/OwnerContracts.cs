using FluentValidation;
using MiBus.Domain.Fleet;

namespace MiBus.Application.Fleet;

public sealed record OwnerResponse(
    Guid Id,
    string FullName,
    string? Ci,
    string? Phone,
    int BusCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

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
    DateTimeOffset UpdatedAt);

public sealed record SaveOwnerRequest(string FullName, string? Ci = null, string? Phone = null);

public sealed class SaveOwnerRequestValidator : AbstractValidator<SaveOwnerRequest>
{
    public SaveOwnerRequestValidator()
    {
        RuleFor(r => r.FullName).PersonName("el nombre del propietario", Owner.FullNameMaxLength);
        RuleFor(r => r.Ci!).Ci().When(r => !string.IsNullOrWhiteSpace(r.Ci));
        RuleFor(r => r.Phone!).Phone().When(r => !string.IsNullOrWhiteSpace(r.Phone));
    }
}
