namespace TranslationPortal.Tests.Support;

/// <summary>The window's own acts, as a quit asks for them on the window's thread.</summary>
internal sealed class QuitWindowActs
{
    private readonly ManualResetEventSlim closed = new();

    public int Minimized { get; private set; }

    public int Closed { get; private set; }

    public long PlayedAtClose { get; private set; } = -1;

    public static QuitWindowActs ShowIn(AppRig app, Func<long>? playedFrames = null)
    {
        var acts = new QuitWindowActs();
        app.WindowThread.Run(() => app.Host.Quit.ShowIn(() => acts.Minimized++, () =>
        {
            acts.Closed++;
            acts.PlayedAtClose = playedFrames?.Invoke() ?? -1;
            acts.closed.Set();
        }));
        return acts;
    }

    /// <summary>A close queued from Audio's report reaches the window's thread by way of the thread pool.</summary>
    public void WaitForClose() => Assert.True(closed.Wait(EventWait.Limit), "The window was not closed.");
}
