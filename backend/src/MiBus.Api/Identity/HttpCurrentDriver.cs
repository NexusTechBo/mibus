using MiBus.Api.Auth;
using MiBus.Application.Identity;

namespace MiBus.Api.Identity;

internal sealed class HttpCurrentDriver(IHttpContextAccessor httpContextAccessor) : ICurrentDriver
{
    public Guid DriverId =>
        httpContextAccessor.HttpContext?.User.TryGetDriverIdentity(out var driver) == true
            ? driver.DriverId
            : throw new InvalidOperationException("La operación requiere un chofer autenticado.");
}
