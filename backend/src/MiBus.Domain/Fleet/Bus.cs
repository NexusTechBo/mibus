using MiBus.Domain.Common;

namespace MiBus.Domain.Fleet;

public sealed class Bus : Entity, ITenantOwned
{
    public const int MinCapacity = 1;
    public const int MaxCapacity = 100;

    private Bus()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid LineId { get; private set; }

    public Guid? OwnerId { get; private set; }

    public string Plate { get; private set; } = string.Empty;

    public string InternalNumber { get; private set; } = string.Empty;

    public VehicleType VehicleType { get; private set; }

    public int Capacity { get; private set; }

    public BusStatus Status { get; private set; }

    public static Bus Create(
        Guid lineId,
        Guid? ownerId,
        string plate,
        string internalNumber,
        VehicleType vehicleType,
        int capacity)
    {
        var bus = new Bus { Status = BusStatus.Active };
        bus.AssignLine(lineId);
        bus.AssignOwner(ownerId);
        bus.UpdateDetails(plate, internalNumber, vehicleType, capacity);
        return bus;
    }

    public void UpdateDetails(string plate, string internalNumber, VehicleType vehicleType, int capacity)
    {
        EnsureNotRetired();
        if (!Enum.IsDefined(vehicleType))
        {
            throw new DomainException("El tipo de vehículo no es válido.");
        }

        if (capacity is < MinCapacity or > MaxCapacity)
        {
            throw new DomainException($"La capacidad debe estar entre {MinCapacity} y {MaxCapacity} pasajeros.");
        }

        Plate = FleetText.Plate(plate);
        InternalNumber = FleetText.InternalNumber(internalNumber);
        VehicleType = vehicleType;
        Capacity = capacity;
    }

    public void AssignLine(Guid lineId)
    {
        EnsureNotRetired();
        LineId = lineId != Guid.Empty ? lineId : throw new DomainException("Seleccione la línea del bus.");
    }

    public void AssignOwner(Guid? ownerId)
    {
        EnsureNotRetired();
        OwnerId = ownerId == Guid.Empty ? throw new DomainException("El propietario no es válido.") : ownerId;
    }

    public void SendToWorkshop()
    {
        if (Status != BusStatus.Active)
        {
            throw new DomainException("Solo un bus activo puede pasar a taller.");
        }

        Status = BusStatus.Workshop;
    }

    public void ReturnToService()
    {
        if (Status != BusStatus.Workshop)
        {
            throw new DomainException("Solo un bus en taller puede volver al servicio.");
        }

        Status = BusStatus.Active;
    }

    public void Retire()
    {
        EnsureNotRetired();
        Status = BusStatus.Retired;
    }

    private void EnsureNotRetired()
    {
        if (Status == BusStatus.Retired)
        {
            throw new DomainException("El bus está dado de baja y no se puede modificar.");
        }
    }
}
