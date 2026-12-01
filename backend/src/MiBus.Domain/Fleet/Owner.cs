using MiBus.Domain.Common;

namespace MiBus.Domain.Fleet;

public sealed class Owner : Entity, ITenantOwned
{
    public const int FullNameMaxLength = 120;

    private Owner()
    {
    }

    public Guid TenantId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string? Ci { get; private set; }

    public string? Phone { get; private set; }

    public static Owner Create(string fullName, string? ci, string? phone)
    {
        var owner = new Owner();
        owner.Update(fullName, ci, phone);
        return owner;
    }

    public void Update(string fullName, string? ci, string? phone)
    {
        FullName = DomainText.RequiredName(fullName, FullNameMaxLength, "el nombre del propietario");
        Ci = FleetText.OptionalCi(ci);
        Phone = FleetText.OptionalPhone(phone);
    }
}
