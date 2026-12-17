using System.Runtime.ExceptionServices;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>One copy per Windows sign-in, and a later start asking it to show its window (G22, Approach).</summary>
[Collection(OneCopyPlace.Name)]
public sealed class OneCopyTests
{
    [Fact]
    public void The_place_and_the_signal_belong_to_the_sign_in_session_not_the_whole_pc()
    {
        Assert.StartsWith(@"Local\", OneCopy.PlaceName, StringComparison.Ordinal);
        Assert.StartsWith(@"Local\", OneCopy.ShowSignalName, StringComparison.Ordinal);
    }

    [Fact]
    public void A_later_start_finds_the_place_held_and_its_ask_reaches_the_running_copy()
    {
        using var running = TakeOrFail();
        using var shown = new ManualResetEventSlim();
        running.OnShowAsked(shown.Set);

        // The mutex belongs to the thread that took it, so the later start is made from another thread.
        var later = OnAnotherThread(OneCopy.TryTake);
        Assert.Null(later);
        OneCopy.AskRunningCopyToShow();

        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)), "The running copy was not asked to show its window.");
    }

    [Fact]
    public void An_ask_made_while_the_running_copy_is_still_starting_is_answered_once_it_listens()
    {
        using var running = TakeOrFail();
        OneCopy.AskRunningCopyToShow();
        using var shown = new ManualResetEventSlim();

        running.OnShowAsked(shown.Set);

        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)), "An ask made during the start was lost.");
    }

    [Fact]
    public void An_ask_made_before_the_running_copy_has_opened_its_signal_still_reaches_it()
    {
        var asking = new Thread(OneCopy.AskRunningCopyToShow);
        asking.Start();
        // The ask found no signal and waits for one: no copy has taken the place yet.
        Assert.True(
            SpinWait.SpinUntil(() => asking.ThreadState.HasFlag(ThreadState.WaitSleepJoin), TimeSpan.FromSeconds(2)),
            "The ask did not wait for a copy that is taking the place.");
        using var shown = new ManualResetEventSlim();

        using (var running = TakeOrFail())
        {
            running.OnShowAsked(shown.Set);
            Assert.True(shown.Wait(TimeSpan.FromSeconds(5)), "An ask made just before the copy opened its signal was lost.");
        }

        asking.Join();
    }

    [Fact]
    public void Once_the_running_copy_ends_the_next_start_takes_the_place()
    {
        TakeOrFail().Dispose();

        var next = OnAnotherThread(() =>
        {
            var taken = OneCopy.TryTake();
            var held = taken is not null;
            taken?.Dispose();
            return held;
        });

        Assert.True(next);
    }

    internal static OneCopy TakeOrFail() =>
        OneCopy.TryTake() ?? throw new InvalidOperationException("A copy of TranslationPortal runs in this session: close it to run this check.");

    /// <summary>Runs <paramref name="work"/> on a thread of its own, as another process would, and rethrows what it threw.</summary>
    internal static T OnAnotherThread<T>(Func<T> work)
    {
        T result = default!;
        ExceptionDispatchInfo? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception e)
            {
                thrown = ExceptionDispatchInfo.Capture(e);
            }
        });
        thread.Start();
        thread.Join();
        thrown?.Throw();
        return result;
    }
}
