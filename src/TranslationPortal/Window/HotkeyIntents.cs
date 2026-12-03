using TranslationPortal.Directions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The page's hotkey assignment (G11, Composition Hotkeys): asked to assign a hotkey, Hotkeys reports the next
/// combination pressed instead of acting on it, and Settings saves it, refusing one another hotkey already has. One
/// assignment waits at a time; until it ends no hotkey acts, so stopping it, or the page going away, lets every hotkey
/// act again. Its state follows every saved document, whoever saved it. A refused assignment is held, naming its hotkey,
/// until the next assignment starts; an accepted one is told once, to the page that asked for it.
/// </summary>
internal sealed class HotkeyIntents : IDisposable
{
    internal const string AssignName = "assign-hotkey";
    internal const string StopName = "stop-assigning-hotkey";

    private readonly object gate = new();
    // Held across a save, so a stop or Dispose waits for one in progress and no save starts after it. Taken before
    // Settings' lock, never inside gate: Settings hands each saved document to OnDocument under its own lock.
    private readonly object saving = new();
    private readonly HotkeysPart hotkeys;
    private readonly SettingsStore settings;
    private readonly IDisposable subscription;
    private SettingsDocument document;
    private HotkeyAction? waiting;
    private long waitingPage;
    private CancellationTokenSource? pendingAsk;
    private HotkeyRefusal? refusal;
    private long refusals;
    private (string Words, long Page)? confirmation;
    private bool disposed;

    public HotkeyIntents(HotkeysPart hotkeys, SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(hotkeys);
        ArgumentNullException.ThrowIfNull(settings);
        this.hotkeys = hotkeys;
        this.settings = settings;
        document = settings.Current;
        subscription = settings.Subscribe(OnDocument);
    }

    /// <summary>Raised at every change of <see cref="State"/>, on whichever thread made it; a handler must return at once.</summary>
    public event Action? Changed;

    public HotkeysState State
    {
        get
        {
            lock (gate)
            {
                return new HotkeysState(document, waiting, refusal);
            }
        }
    }

    public static bool Handles(string name) => name is AssignName or StopName;

    /// <summary>The words for <paramref name="hotkey"/>, as the user's keyboard names it.</summary>
    public string Say(Hotkey hotkey) => hotkeys.Say(hotkey);

    /// <summary>
    /// Answers at once: an assignment asked by the page of <paramref name="pageGeneration"/> starts waiting for its
    /// combination, or a waiting one is stopped.
    /// </summary>
    public IntentAnswer Ask(Intent intent, long pageGeneration)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (intent.Name == StopName)
        {
            if (intent.Arguments.Count != 0)
            {
                return IntentAnswer.No("Stopping an assignment takes no arguments.");
            }

            // Accepted even when the combination ended the wait first: the page may not have heard yet.
            StopWaiting();
            return IntentAnswer.Yes;
        }

        if (intent.Arguments.Count != 1 || !HotkeyMessages.TryParseAction(intent.Arguments.GetValueOrDefault("hotkey"), out var action))
        {
            return IntentAnswer.No("Choose a hotkey from the Hotkeys & sounds view.");
        }

        return Assign(action, pageGeneration);
    }

    /// <summary>
    /// The accepted assignment's words not yet told, when the page of <paramref name="pageGeneration"/> asked for it; a
    /// page loaded since is told nothing of it. Either way they are never told again.
    /// </summary>
    public string? TakeConfirmation(long pageGeneration)
    {
        lock (gate)
        {
            var taken = confirmation;
            confirmation = null;
            return taken is { } told && told.Page == pageGeneration ? told.Words : null;
        }
    }

    /// <summary>Stops the assignment waiting, if any, leaving every hotkey as it was and acting again.</summary>
    public void StopWaiting()
    {
        CancellationTokenSource? stopped;
        // Waits for a combination being saved, so a stop never answers before that save lands.
        lock (saving)
        {
            lock (gate)
            {
                stopped = pendingAsk;
                pendingAsk = null;
                waiting = null;
            }
        }

        if (stopped is not null)
        {
            // Outside the lock: the cancellation runs Hotkeys' withdrawal, which ends the ask before this returns.
            stopped.Cancel();
            Changed?.Invoke();
        }
    }

    /// <summary>Stops a waiting assignment, waits for a save in progress, and stops following Settings. A second call does nothing.</summary>
    public void Dispose()
    {
        CancellationTokenSource? stopped;
        lock (saving)
        {
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                stopped = pendingAsk;
                pendingAsk = null;
                waiting = null;
            }
        }

        stopped?.Cancel();
        subscription.Dispose();
        // The window may be gone after the shutdown: nothing more is announced.
        Changed = null;
    }

    private IntentAnswer Assign(HotkeyAction action, long pageGeneration)
    {
        // Never disposed: a stop or the shutdown may cancel it after the assignment has finished, and it holds no timer.
        CancellationTokenSource cancel;
        lock (gate)
        {
            if (disposed)
            {
                return IntentAnswer.No("TranslationPortal is closing.");
            }

            if (waiting is { } other)
            {
                return IntentAnswer.No($"The {HotkeyMessages.Label(other)} hotkey is waiting for a key. Press one, or stop that assignment first.");
            }

            waiting = action;
            waitingPage = pageGeneration;
            pendingAsk = cancel = new CancellationTokenSource();
            // A confirmation not yet delivered stays: the next state sent to its page still carries it.
            refusal = null;
        }

        hotkeys.AskForCombination(cancel.Token).ContinueWith(
            asked => Finish(action, cancel, asked), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        Changed?.Invoke();
        return new IntentAnswer(true, $"Press the key or combination for {HotkeyMessages.Label(action)}.");
    }

    private void Finish(HotkeyAction action, CancellationTokenSource cancel, Task<Hotkey> asked)
    {
        if (!asked.IsCompletedSuccessfully)
        {
            // Withdrawn by Hotkeys itself (its shutdown); a stop here has already cleared the slot.
            if (Release(cancel))
            {
                Changed?.Invoke();
            }

            return;
        }

        var combination = asked.Result;
        long askedBy;
        lock (saving)
        {
            lock (gate)
            {
                // Stopped, or closing, after the combination was pressed: nothing is saved.
                if (disposed || pendingAsk != cancel)
                {
                    return;
                }

                askedBy = waitingPage;
            }

            var outcome = Save(action, combination);
            // Still under the save's lock, so a stop arriving now waits and the outcome is never lost between the two.
            lock (gate)
            {
                Release(cancel);
                if (outcome.Accepted)
                {
                    confirmation = (outcome.Reason!, askedBy);
                }
                else
                {
                    refusal = new HotkeyRefusal(action, outcome.Reason!, ++refusals);
                }
            }
        }

        Changed?.Invoke();
    }

    private IntentAnswer Save(HotkeyAction action, Hotkey combination)
    {
        var before = settings.Current;
        var result = settings.AssignHotkey(action, combination);
        var words = hotkeys.Say(combination);
        if (result.IsSaved)
        {
            return new IntentAnswer(true, $"{words} is now the {HotkeyMessages.Label(action)} hotkey.");
        }

        // Settings refuses a combination another hotkey has (G11); the view names which, and what stays.
        var holder = before.Hotkeys.FirstOrDefault(entry => entry.Key != action && entry.Value == combination);
        if (result.Outcome == SettingsOutcome.Refused && holder.Value.NamesAKey)
        {
            var kept = before.Hotkeys.TryGetValue(action, out var current)
                ? $"{HotkeyMessages.Capitalized(action)} still uses {hotkeys.Say(current)}."
                : $"{HotkeyMessages.Capitalized(action)} stays unassigned.";
            return IntentAnswer.No($"{words} is already the {HotkeyMessages.Label(holder.Key)} hotkey. {kept}");
        }

        return IntentAnswer.No($"The {HotkeyMessages.Label(action)} hotkey was not changed. {result.Reason}");
    }

    private bool Release(CancellationTokenSource cancel)
    {
        lock (gate)
        {
            if (pendingAsk != cancel)
            {
                return false;
            }

            pendingAsk = null;
            waiting = null;
            return true;
        }
    }

    private void OnDocument(SettingsDocument saved)
    {
        lock (gate)
        {
            document = saved;
        }

        Changed?.Invoke();
    }
}

/// <summary>What the Hotkeys &amp; sounds view shows: the saved document's hotkeys and silencing, the hotkey waiting for its combination, and the last assignment if it was refused.</summary>
internal sealed record HotkeysState(SettingsDocument Document, HotkeyAction? Waiting, HotkeyRefusal? Refusal);

/// <summary>An assignment not saved: the hotkey that was being assigned, why, and which refusal this is, so the page can tell an identical one again from the one it was shown.</summary>
internal sealed record HotkeyRefusal(HotkeyAction Hotkey, string Words, long Occurrence);
