using System.Globalization;
using MiBus.Api.Auth;
using MiBus.Application.Identity;

namespace MiBus.Api.Identity;

internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid UserId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            var subject = user?.Identity?.IsAuthenticated == true ? user.FindFirst(AuthClaimTypes.Subject)?.Value : null;
            return Guid.TryParse(subject, CultureInfo.InvariantCulture, out var userId) && userId != Guid.Empty
                ? userId
                : throw new InvalidOperationException("La operación requiere un usuario autenticado.");
        }
    }
}
