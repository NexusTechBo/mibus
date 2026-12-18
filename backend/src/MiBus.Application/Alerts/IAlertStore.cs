using MiBus.Domain.Alerts;

namespace MiBus.Application.Alerts;

public interface IAlertStore
{
    Task<bool> TryOpenAsync(Alert alert, CancellationToken cancellationToken);
}
