using TranslationPortal.Directions;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>What the page is shown of an import: the file waiting for the user's answer with what it would replace, and why the last one ended unanswered.</summary>
internal sealed record SettingsImportState(string? File, IReadOnlyList<SettingsDifference> Differences, string? Notice);

/// <summary>
/// Importing a file the user named (G31, State Export and import). Settings reads and checks it once; the document read
/// then waits, beside the comparison with the saved one, for the user to confirm or cancel. A confirmation replaces
/// everything saved with exactly that document in one save, which Directions takes as one new document.
/// </summary>
internal sealed class SettingsImportIntents : IDisposable
{
    public const string ConfirmName = "confirm-import";
    public const string CancelName = "cancel-import";

    private const string ChangedNotice = "Your settings changed while the import waited, so nothing was imported. Import the file again to compare it with them.";

    private readonly object gate = new();
    private readonly SettingsStore settings;
    private readonly DirectionsPart directions;
    private readonly Func<Hotkey, string> say;
    private readonly IDisposable subscription;

    // The pending import ends when its confirmation arrives, whatever then comes of the save; at a cancel; when a page loads
    // or goes away, since no page is left showing its comparison; and when any other document is saved, since the
    // comparison no longer shows what a confirmation would replace.
    private Pending? pending;
    private string? notice;

    // Raised whenever a page loads or goes away: a file read for an earlier page is not held for the next one.
    private long page;

    public SettingsImportIntents(SettingsStore settings, DirectionsPart directions, Func<Hotkey, string> say)
    {
        this.settings = settings;
        this.directions = directions;
        this.say = say;
        subscription = settings.Subscribe(OnSaved);
    }

    /// <summary>Raised on any thread whenever <see cref="State"/> changes.</summary>
    public event Action? Changed;

    public static bool Handles(string name) => name is ConfirmName or CancelName;

    public bool IsWaiting
    {
        get
        {
            lock (gate)
            {
                return pending is not null;
            }
        }
    }

    public SettingsImportState State
    {
        get
        {
            lock (gate)
            {
                return new SettingsImportState(pending?.File, pending?.Differences ?? [], notice);
            }
        }
    }

    /// <summary>On the window's thread, as an import is asked: the page it is asked for, and no notice of an earlier import left showing.</summary>
    public long Asked()
    {
        lock (gate)
        {
            notice = null;
            return page;
        }
    }

    /// <summary>
    /// On Settings' saves thread: reads the file named for the page <paramref name="askedFor"/>, and either refuses it or
    /// holds it for the user's answer, unless that page has gone.
    /// </summary>
    public IntentAnswer Read(string path, long askedFor)
    {
        var reading = settings.ReadImport(path);
        if (reading.Import is not { } import)
        {
            return IntentAnswer.No(reading.Refusal!);
        }

        var differences = SettingsComparison.Differences(import.Replaces, import.Document, say);
        lock (gate)
        {
            if (page != askedFor)
            {
                return IntentAnswer.No("The window was reloaded while the file was read, so nothing was imported. Import it again.");
            }

            pending = new Pending(import, Path.GetFileName(path), differences);
            notice = null;
        }

        Changed?.Invoke();
        // A save that came between the read and the hold: the comparison is already stale.
        OnSaved(settings.Current);
        return IntentAnswer.Yes;
    }

    /// <summary>
    /// Answers a confirmation, queued on Settings' saves thread behind the saves asked before it, or a cancel, at once.
    /// Neither takes arguments: the page names no file and holds no document.
    /// </summary>
    public Task<IntentAnswer> Ask(Intent intent, SettingsIntents saves)
    {
        if (intent.Arguments.Count != 0)
        {
            return Task.FromResult(IntentAnswer.No("The page sent an import answer this version cannot read. Nothing was imported."));
        }

        if (intent.Name == CancelName)
        {
            End(null);
            return Task.FromResult(new IntentAnswer(true, "Nothing was imported."));
        }

        // Taken as the confirmation arrives: what the user confirmed is the import shown now, and no later read, reload or
        // close can put another in its place or drop it before the save runs.
        Pending? taken;
        lock (gate)
        {
            taken = pending;
            pending = null;
        }

        if (taken is null)
        {
            return Task.FromResult(IntentAnswer.No("No import is waiting for an answer. Nothing was imported."));
        }

        Changed?.Invoke();
        return saves.QueueInOrder(() => Confirm(taken));
    }

    /// <summary>
    /// On the window's thread: the page that showed the comparison has gone or loaded again. Raises nothing: no page is
    /// listening, or the host sends the page that loaded the state itself.
    /// </summary>
    public void EndForPage()
    {
        lock (gate)
        {
            page++;
            pending = null;
            notice = null;
        }
    }

    public void Dispose() => subscription.Dispose();

    // On Settings' saves thread, behind the saves asked before the confirmation; Settings refuses it if one of them changed anything.
    private IntentAnswer Confirm(Pending taken)
    {
        var result = settings.Import(taken.Import);
        if (!result.IsSaved)
        {
            return IntentAnswer.No(result.Reason!);
        }

        // Answered once Directions has acted on the new document, as each choice made by hand is.
        directions.Drained().GetAwaiter().GetResult();
        // An import that changes a governing profile empties conversation memory: its confirmation joins that clearing.
        return SelectionConfirmations.Profiles($"Everything saved was replaced with {taken.File}.", settings.Current);
    }

    private void OnSaved(SettingsDocument document)
    {
        lock (gate)
        {
            if (pending is null || ReferenceEquals(document, pending.Import.Replaces))
            {
                return;
            }
        }

        End(ChangedNotice);
    }

    private void End(string? why)
    {
        lock (gate)
        {
            if (pending is null)
            {
                return;
            }

            pending = null;
            notice = why;
        }

        Changed?.Invoke();
    }

    private sealed record Pending(SettingsImport Import, string File, IReadOnlyList<SettingsDifference> Differences);
}
