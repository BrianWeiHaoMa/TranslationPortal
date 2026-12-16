using System.Text.Json.Nodes;
using TranslationPortal.Clock;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// What closing the window means while a direction is on: the native title names the modes in effect, and a close by the
/// user while Outgoing is not Off or Incoming is on asks the page once before quitting. <c>Minimize instead</c> and a
/// cancel leave both directions as they are; <c>Quit</c>, the page's or the tray's, hands Directions its one quit (R1),
/// which switches off each direction that was on with its sound, lets the headphones play those sounds to their end
/// (G30), within <see cref="SoundsLimit"/> on the one clock, and only then closes.
/// Only a close inside the window's <c>SC_CLOSE</c> command counts as the user's (title-bar Close, Alt+F4, the taskbar's
/// Close window, and Task Manager's End task, which Windows sends the same way): Windows ending the session, a raw
/// <c>WM_CLOSE</c>, the app's own close, and a close while no page can answer are never held. Runs on the window's
/// thread, except where a member says otherwise.
/// </summary>
internal sealed class QuitIntents(Action<Action> toWindowThread)
{
    public const string QuestionType = "quit-question";
    public const string AnswerName = "quit-answer";

    /// <summary>Set on a <see cref="QuestionType"/> message that takes the open question off the page.</summary>
    public const string DismissedField = "dismissed";
    public const string ProductTitle = "TranslationPortal";

    /// <summary>The longest a confirmed quit waits for its Off sounds: a stream that stopped playing never holds it up.</summary>
    internal static readonly TimeSpan SoundsLimit = TimeSpan.FromSeconds(2);

    private readonly object gate = new();
    private DirectionsPart? directions;
    private Func<Task>? soundsPlayed;
    private IClock? clock;

    private DirectionsView? view;
    private string title = ProductTitle;
    private long requests;
    private (long Request, long Generation)? asked;
    private bool quitting;
    private bool closeAllowed;
    private Action? minimize;
    private Action? close;

    /// <summary>The title changed with the modes; raised with the new text.</summary>
    public event Action<string>? TitleChanged;

    public string Title => title;

    /// <summary>A quit is under way or done: no close is held or turned into hiding any more.</summary>
    public bool Ending => quitting || closeAllowed;

    /// <summary>A quit question is currently open on the page or shutdown is already under way.</summary>
    public bool HasOpenQuestion => asked is not null || Ending;

    public static bool Handles(string name) => name == AnswerName;

    /// <summary>The native title for the modes in effect, the product's name last, as Alt+Tab and the taskbar show it.</summary>
    public static string TitleFor(OutgoingMode mode, bool incomingOn)
    {
        var outgoing = mode switch
        {
            OutgoingMode.Translating => "Translating · ",
            OutgoingMode.PassThrough => "Pass-through · ",
            _ => "",
        };
        return outgoing + (incomingOn ? "Incoming on · " : "") + ProductTitle;
    }

    /// <summary>From the starting thread, once: what a confirmed quit switches Off, waits for, and times by.</summary>
    public void Attach(DirectionsPart started, Func<Task> headphoneSoundsPlayed, IClock runClock)
    {
        lock (gate)
        {
            directions = started;
            soundsPlayed = headphoneSoundsPlayed;
            clock = runClock;
        }
    }

    /// <summary>The window's own acts: minimizing it, and closing it once the question allows.</summary>
    public void ShowIn(Action minimizeWindow, Action closeWindow)
    {
        minimize = minimizeWindow;
        close = closeWindow;
    }

    public void ViewShown(DirectionsView shown, Action<string> toPage)
    {
        view = shown;
        var next = TitleFor(shown.Mode, shown.Incoming.On);
        if (next != title)
        {
            title = next;
            TitleChanged?.Invoke(next);
        }

        // If every direction turns off while the question stands open, there is nothing left to warn about (G6, G13).
        if (asked is not null && shown.Mode == OutgoingMode.Off && !shown.Incoming.On)
        {
            Dismiss(toPage);
        }
    }

    /// <summary>
    /// The window is closing for <paramref name="reason"/>; true holds it open. <paramref name="listening"/> is the page
    /// generation that has loaded and listens, or null when no page can answer.
    /// </summary>
    public bool HoldClose(CloseReason reason, long? listening, Action<string> toPage, Action? beforeAsk = null)
    {
        if (closeAllowed || reason != CloseReason.UserClosing)
        {
            return false;
        }

        if (quitting)
        {
            // A second press while the Off sounds play waits with them; the wait is bounded.
            beforeAsk?.Invoke();
            return true;
        }

        if (view is null || (view.Mode == OutgoingMode.Off && !view.Incoming.On) || listening is not { } generation)
        {
            return false;
        }

        if (asked is { } open && open.Generation == generation)
        {
            beforeAsk?.Invoke();
            return true;
        }

        beforeAsk?.Invoke();
        asked = (++requests, generation);
        toPage(new JsonObject
        {
            ["type"] = QuestionType,
            ["request"] = requests,
            ["outgoing"] = OutgoingModeNames.Name(view.Mode),
            ["incomingOn"] = view.Incoming.On,
        }.ToJsonString());
        return true;
    }

    /// <summary>The page loaded again without a renderer failure: withdraw any open question without closing the window so a later close asks again.</summary>
    public void PageReloaded() => asked = null;

    /// <summary>The page asked failed or disconnected and can answer no more: the close it held goes on.</summary>
    public void PageGone()
    {
        if (asked is null)
        {
            return;
        }

        asked = null;
        // Queued: the page's failure is reported from inside the control's own event.
        toWindowThread(CloseNow);
    }

    /// <summary>The page's answer to question <c>request</c>: <c>minimize</c>, <c>quit</c>, or <c>cancel</c>.</summary>
    public IntentAnswer Answer(Intent intent, long generation)
    {
        var arguments = intent.Arguments;
        if (!arguments.TryGetValue("request", out var requestText) || !long.TryParse(requestText, out var request)
            || !arguments.TryGetValue("answer", out var answer) || answer is not ("minimize" or "quit" or "cancel"))
        {
            return IntentAnswer.No("The answer must name the question and be minimize, quit, or cancel.");
        }

        if (asked != (request, generation))
        {
            return IntentAnswer.No("That question is no longer open.");
        }

        asked = null;
        if (answer == "minimize")
        {
            minimize?.Invoke();
        }
        else if (answer == "quit")
        {
            quitting = true;
            SwitchOffThenClose();
        }

        return IntentAnswer.Yes;
    }

    /// <summary>
    /// The tray menu's Quit, a choice already made: no question; any question open is taken off the page through
    /// <paramref name="toPage"/> and no longer answered, and the quit goes on as after a confirmed one.
    /// </summary>
    public void QuitFromTray(Action<string> toPage)
    {
        if (quitting || closeAllowed)
        {
            return;
        }

        Dismiss(toPage);
        quitting = true;
        // Through Directions even with both directions shown off: a test, listening, or a preparation may still run.
        SwitchOffThenClose();
    }

    /// <summary>
    /// Takes any open question off the page through <paramref name="toPage"/>; it is no longer answered, and a page that
    /// goes away later closes nothing for it.
    /// </summary>
    public void Dismiss(Action<string> toPage)
    {
        if (asked is not { } open)
        {
            return;
        }

        asked = null;
        toPage(new JsonObject
        {
            ["type"] = QuestionType,
            ["request"] = open.Request,
            [DismissedField] = true,
        }.ToJsonString());
    }

    private void SwitchOffThenClose()
    {
        DirectionsPart? running;
        Func<Task>? played;
        IClock? runClock;
        lock (gate)
        {
            (running, played, runClock) = (directions, soundsPlayed, clock);
        }

        if (running is null || played is null || runClock is null)
        {
            CloseNow();
            return;
        }

        // The limit runs from the answer, so a quit Directions never completes holds the close no longer than sounds would.
        var limit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wake = runClock.WakeAt(runClock.Now + SoundsLimit, () => limit.TrySetResult());
        // The quit hands Audio its Off sounds before it completes, so the headphones hold them by the time the wait
        // starts. Run where it completes (Directions' thread): with nothing left to play, the close is queued before
        // Directions takes its next event.
        var soundsEnded = running.ShutDown()
            .ContinueWith(_ => SoundsOf(played), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default)
            .Unwrap();
        Task.WhenAny(soundsEnded, limit.Task).ContinueWith(_ =>
        {
            wake.Dispose();
            toWindowThread(CloseNow);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private static Task SoundsOf(Func<Task> played)
    {
        try
        {
            return played();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return Task.CompletedTask;
        }
    }

    private void CloseNow()
    {
        closeAllowed = true;
        close?.Invoke();
    }
}
