using MiBus.Application.Public;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class PublicLineDirectoryTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly ManualTimeProvider _clock = new(Now);
    private readonly Guid _publicLine = Guid.NewGuid();
    private int _loads;

    private async Task<IReadOnlyCollection<Guid>> LoadAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _loads);
        await Task.Delay(30, cancellationToken);
        return [_publicLine];
    }

    [Fact]
    public async Task IsPublic_ConcurrentAndUnknownLines_AreAnsweredFromOneLoad()
    {
        var directory = new PublicLineDirectory(LoadAsync, _clock);

        var answers = await Task.WhenAll(Enumerable.Range(0, 50)
            .Select(i => directory.IsPublicAsync(i == 0 ? _publicLine : Guid.NewGuid(), _ct).AsTask()));
        for (var i = 0; i < 1000; i++)
        {
            Assert.False(await directory.IsPublicAsync(Guid.NewGuid(), _ct));
        }

        Assert.True(answers[0]);
        Assert.All(answers.Skip(1), Assert.False);
        Assert.Equal(1, _loads);
    }

    [Fact]
    public async Task IsPublic_AfterSixtySeconds_ReloadsTheSet()
    {
        var directory = new PublicLineDirectory(LoadAsync, _clock);
        await directory.IsPublicAsync(_publicLine, _ct);

        _clock.Now = Now.AddSeconds(59);
        await directory.IsPublicAsync(_publicLine, _ct);
        _clock.Now = Now.AddSeconds(61);
        await directory.IsPublicAsync(_publicLine, _ct);

        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task IsPublic_FailedLoad_IsRetriedOnTheNextCall()
    {
        var attempts = 0;
        var directory = new PublicLineDirectory(
            _ => ++attempts == 1 ? throw new InvalidOperationException("sin base") : Task.FromResult<IReadOnlyCollection<Guid>>([_publicLine]),
            _clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() => directory.IsPublicAsync(_publicLine, _ct).AsTask());

        Assert.True(await directory.IsPublicAsync(_publicLine, _ct));
    }
}
