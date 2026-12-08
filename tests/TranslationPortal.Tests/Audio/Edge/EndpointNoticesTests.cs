using TranslationPortal.Audio.Edge;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio.Edge;

/// <summary>
/// Windows' endpoint notifications reach Audio on a thread from which it may open and close streams, never inside
/// Windows' own notification call (S7; IAudioEdge.EndpointsChanged).
/// </summary>
public sealed class EndpointNoticesTests
{
    private static readonly TimeSpan Patience = EventWait.Limit;

    [Fact]
    public async Task A_notification_returns_before_the_notice_is_raised_and_the_notice_runs_on_another_thread()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Thread? raisedOn = null;
        using var notices = new EndpointNotices(() =>
        {
            raisedOn = Thread.CurrentThread;
            entered.Set();
            release.Wait(Patience);
        });

        // Windows' call: it must return while the notice is still in progress.
        Thread? notifiedOn = null;
        var windowsCall = Task.Run(() =>
        {
            notifiedOn = Thread.CurrentThread;
            notices.Notify();
        });

        Assert.Same(windowsCall, await Task.WhenAny(windowsCall, Task.Delay(Patience)));
        Assert.True(entered.Wait(Patience), "No notice was raised.");
        Assert.NotSame(notifiedOn, raisedOn);
        release.Set();
    }

    [Fact]
    public void Once_disposed_a_notification_raises_nothing()
    {
        var raised = 0;
        var notices = new EndpointNotices(() => Interlocked.Increment(ref raised));
        notices.Dispose();

        notices.Notify();

        Assert.Equal(0, Volatile.Read(ref raised));
    }
}
