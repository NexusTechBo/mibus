namespace MiBus.Application.Identity;

public sealed class LoginPolicyOptions
{
    public int MaxFailedAttempts { get; init; } = 5;

    public TimeSpan LockoutDuration { get; init; } = TimeSpan.FromMinutes(15);

    public TimeSpan PanelRefreshSlidingLifetime { get; init; } = TimeSpan.FromHours(12);

    public TimeSpan PanelRefreshAbsoluteLifetime { get; init; } = TimeSpan.FromDays(7);

    public TimeSpan DriverRefreshSlidingLifetime { get; init; } = TimeSpan.FromDays(30);

    public TimeSpan DriverRefreshAbsoluteLifetime { get; init; } = TimeSpan.FromDays(365);

    public TimeSpan DriverRefreshGracePeriod { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan RefreshConcurrencyWindow { get; init; } = TimeSpan.FromSeconds(5);

    public int RecoveryCodeCount { get; init; } = 10;
}
