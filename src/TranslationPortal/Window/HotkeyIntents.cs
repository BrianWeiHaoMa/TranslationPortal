using System.Threading.Channels;
using TranslationPortal.Directions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The page's hotkey assignment (G11, Composition Hotkeys): asked to assign a hotkey, Hotkeys reports each combination
/// pressed instead of acting on it, and Settings saves it, refusing one another hotkey already has. Escape alone binds
/// nothing and ends the wait; a combination refused as another hotkey's is held, naming its hotkey, while the wait goes on
/// for the next; a save failing otherwise ends the wait with its refusal. One assignment waits at a time; until it ends
/// no hotkey acts, so stopping it, or the page going away, lets every hotkey act again. Its state follows every saved
/// document, whoever saved it. A refusal is held until the next assignment starts or a combination is saved; an accepted
/// assignment is told once, to the page that asked for it.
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

    /// <summary>Stops the assignment waiting, if any, leaving every hotkey as it was and acting again. Returns true when a wait was active.</summary>
    public bool StopWaiting(bool notify = true)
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

        if (stopped is null)
        {
            return false;
        }

        // Outside the lock: the cancellation runs Hotkeys' withdrawal, which ends the ask before this returns.
        stopped.Cancel();
        if (notify)
        {
            Changed?.Invoke();
        }

        return true;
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

        var combinations = hotkeys.AskForCombinations(cancel.Token);
        _ = Task.Run(() => TakeEach(action, cancel, combinations), CancellationToken.None);
        Changed?.Invoke();
        return new IntentAnswer(true, $"Press the keys or mouse button for {HotkeyMessages.Label(action)}.");
    }

    /// <summary>Takes each combination pressed for <paramref name="action"/>, in order, until one ends the wait or the ask ends.</summary>
    private async Task TakeEach(HotkeyAction action, CancellationTokenSource cancel, ChannelReader<Hotkey> combinations)
    {
        await foreach (var combination in combinations.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            if (!Take(action, cancel, combination))
            {
                return;
            }
        }

        // Withdrawn by Hotkeys itself (its shutdown); a stop here has already cleared the slot.
        if (Release(cancel))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Takes one combination; true while the wait goes on for the next.</summary>
    private bool Take(HotkeyAction action, CancellationTokenSource cancel, Hotkey combination)
    {
        long askedBy;
        bool waitsOn;
        lock (saving)
        {
            lock (gate)
            {
                // Stopped, or closing, after the combination was pressed: nothing is saved, and the stop ended the ask.
                if (disposed || pendingAsk != cancel)
                {
                    return false;
                }

                askedBy = waitingPage;
            }

            if (IsEscapeAlone(combination))
            {
                // Hotkeys reports Escape like any other combination; backing out is the assignment's own reading of it.
                Release(cancel);
                waitsOn = false;
            }
            else
            {
                var (outcome, duplicate) = Save(action, combination);
                // Still under the save's lock, so a stop arriving now waits and the outcome is never lost between the two.
                lock (gate)
                {
                    // Only a combination the user can answer with another keeps the row waiting.
                    waitsOn = !outcome.Accepted && duplicate;
                    if (!waitsOn)
                    {
                        Release(cancel);
                    }

                    if (outcome.Accepted)
                    {
                        confirmation = (outcome.Reason!, askedBy);
                        // A refusal of an earlier combination in this wait is answered by this one.
                        refusal = null;
                    }
                    else
                    {
                        refusal = new HotkeyRefusal(action, outcome.Reason!, ++refusals);
                    }
                }
            }
        }

        if (!waitsOn)
        {
            // Outside every lock, as its cancellation takes Hotkeys' lock; before the page hears the wait ended, so by
            // then every hotkey acts again.
            cancel.Cancel();
        }

        Changed?.Invoke();
        return waitsOn;
    }

    /// <summary>Escape with no modifier: by its scan code, or by its virtual-key code when the keyboard gave none.</summary>
    private static bool IsEscapeAlone(Hotkey combination) =>
        combination.Modifiers == HotkeyModifiers.None
        && (combination.HasScanCode ? combination.ScanCode == 0x01 && !combination.Extended : combination.VirtualKey == 0x1B);

    /// <summary>Saves <paramref name="combination"/> for <paramref name="action"/>; the answer, and whether it was refused as another hotkey's.</summary>
    private (IntentAnswer Outcome, bool Duplicate) Save(HotkeyAction action, Hotkey combination)
    {
        var before = settings.Current;
        var result = settings.AssignHotkey(action, combination);
        var words = hotkeys.Say(combination);
        if (result.IsSaved)
        {
            return (new IntentAnswer(true, $"The {HotkeyMessages.Label(action)} hotkey is now {words}"), false);
        }

        // Settings refuses a combination another hotkey has (G11); the view names which, and what stays.
        var holder = before.Hotkeys.FirstOrDefault(entry => entry.Key != action && entry.Value == combination);
        if (result.Outcome == SettingsOutcome.Refused && holder.Value.NamesAKey)
        {
            var kept = before.Hotkeys.TryGetValue(action, out var current)
                ? $"{HotkeyMessages.Capitalized(action)} still uses {hotkeys.Say(current)}."
                : $"{HotkeyMessages.Capitalized(action)} stays unassigned.";
            return (IntentAnswer.No($"{words} is already the {HotkeyMessages.Label(holder.Key)} hotkey. {kept}"), true);
        }

        return (IntentAnswer.No($"The {HotkeyMessages.Label(action)} hotkey was not changed. {result.Reason}"), false);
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
