using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The page's intents on the local engine's model sets and processing (G1, G2, State Models, State Startup on this PC):
/// download, cancel the download, remove, choose the set for this PC, choose Automatic or Processor only, and ask for one
/// new graphics-card attempt. Each is judged against what the models' store and the engine say; one that does not fit is
/// refused and changes nothing. A choice for this PC is written to the startup file before the engine follows it, so a
/// refused write changes nothing. A removal runs away from the window and Directions threads, one at a time, through the
/// local engine's one removal.
/// </summary>
internal sealed class LocalModelIntents
{
    internal const string DownloadName = "download-local-models";
    internal const string CancelName = "cancel-local-models-download";
    internal const string RemoveName = "remove-local-models";
    internal const string ChooseName = "choose-local-model-set";
    internal const string ProcessingName = "set-local-processing";
    internal const string TryCardName = "try-card-on-next-load";
    internal const string SetArgument = "set";
    internal const string ProcessingArgument = "processing";
    internal const string AutomaticValue = "automatic";
    internal const string ProcessorOnlyValue = "processor-only";
    internal const string PromotionNotSaved =
        "The downloaded model set could not be saved as this PC's choice, so the earlier set is still in use. Choose it again.";

    private readonly LocalEngine engine;
    private readonly DirectionsPart directions;
    private readonly StartupFile? startup;
    private readonly IPcGraphicsProbe graphics;
    private readonly LocalModels models;
    private readonly object choices = new();
    private LocalModelSet? promoteWhenVerified;
    private string? saveRefusal;
    private Task<IntentAnswer>? removal;

    /// <param name="startup">This PC's startup file, where the chosen set and the processing preference are kept; null when there is none.</param>
    /// <param name="graphics">This PC's graphics, read once for the run, from which a set is recommended (P3).</param>
    public LocalModelIntents(LocalEngine engine, DirectionsPart directions, StartupFile? startup, IPcGraphicsProbe graphics)
    {
        this.engine = engine;
        this.directions = directions;
        this.startup = startup;
        this.graphics = graphics;
        models = engine.Models;
        // Before the window's listener, so a page told of a verified download already sees its promotion.
        models.SetChanged += _ => PromoteVerifiedDownload();
    }

    /// <summary>The one store of the models.</summary>
    public LocalModels Models => models;

    public bool IsRemoving => Volatile.Read(ref removal) is not null;

    /// <summary>The set recommended for this PC's graphics (P3), among the sets the store serves; null when it serves neither built-in set.</summary>
    public LocalModelSet? RecommendedSet => models.Named(PcGraphics.Recommend(graphics.Read()).Id);

    /// <summary>This PC's graphics as read for the recommendation; null when they could not be read.</summary>
    public PcGraphics? Graphics => graphics.Read();

    /// <summary>The local engine's processing preference, last load and graphics-card attempt (G2).</summary>
    public LocalComputePolicy Compute => engine.ComputePolicy;

    /// <summary>
    /// Raised, on a pool thread or the thread that made it, at every change of any set's state, of the active set, of the
    /// download attempt, of the save refusal, and of the local engine's processing policy.
    /// </summary>
    public event Action Changed
    {
        add
        {
            models.SetChanged += _ => value();
            engine.ComputePolicyChanged += value;
            ChoiceChanged += value;
        }

        remove => throw new NotSupportedException("The window listens for the run.");
    }

    private event Action? ChoiceChanged;

    public static bool Handles(string name) => name is DownloadName or CancelName or RemoveName or ChooseName or ProcessingName or TryCardName;

    /// <summary>
    /// Before Directions starts: serves from the set this PC chose, else the only set downloaded, else the recommended one
    /// (State: Startup on this PC), and loads under this PC's processing preference. A store serving other sets than the
    /// built-in ones keeps its own.
    /// </summary>
    internal static void ApplyStartup(LocalEngine engine, StartupChoices choices, IPcGraphicsProbe graphics)
    {
        var models = engine.Models;
        if (LocalModelPresets.All.All(preset => models.Named(preset.Id) is not null))
        {
            var starting = LocalModelPresets.Starting(
                choices.LocalModelSet, preset => models.StateOf(models.Named(preset.Id)!).IsReady, graphics);
            engine.UseSet(models.Named(starting.Id)!);
        }

        engine.SetProcessing(choices.LocalProcessorOnly ? LocalProcessing.ProcessorOnly : LocalProcessing.Automatic);
    }

    // The window owns the removal slot until it delivers the result, including across page recovery.
    public Task<IntentAnswer> Start(Intent intent)
    {
        if (IsRemoving && intent.Name is not TryCardName)
        {
            return Task.FromResult(IntentAnswer.No("Wait for the local models to be removed."));
        }

        return intent.Name switch
        {
            DownloadName => Task.FromResult(Download(intent)),
            CancelName => Task.FromResult(Cancel(intent)),
            RemoveName => StartRemoval(intent),
            ChooseName => Choose(intent),
            ProcessingName => Task.FromResult(SetProcessing(intent)),
            _ => Task.FromResult(TryCard(intent)),
        };
    }

    // Only the removal that answered frees the slot: a download answer delivered late must not free a removal started since.
    public void Complete(Task<IntentAnswer> answered) => Interlocked.CompareExchange(ref removal, null, answered);

    public void WaitForCompletion() => Volatile.Read(ref removal)?.GetAwaiter().GetResult();

    /// <summary>
    /// The set in use, the latest download attempt and why a verified download did not become this PC's set (until a set
    /// is chosen or downloaded again; otherwise null), read together once a download that ended has been
    /// settled, so a verified download is never said beside the set it replaces before its promotion is handled.
    /// </summary>
    internal (LocalModelSet Active, LocalModelDownloadAttempt? Download, string? SaveRefusal) Settled()
    {
        lock (choices)
        {
            // Read first: an attempt that ends after this read is said as still running, and settled by its own listener.
            var attempt = models.Download;
            SettleEndedDownload(attempt);
            return (models.Active, attempt, saveRefusal);
        }
    }

    /// <summary>The set a download running now targets; null while none runs.</summary>
    public LocalModelSet? Downloading => models.Download is { Outcome: null } attempt ? attempt.Target : null;

    private IntentAnswer Download(Intent intent)
    {
        if (!TryTarget(intent, out var target, out var refusal))
        {
            return refusal;
        }

        if (Downloading is { } running)
        {
            return IntentAnswer.No(running == target
                ? "The local models are already downloading."
                : $"Wait for the {running.Name} download to end, or cancel it.");
        }

        if (models.StateOf(target).IsReady)
        {
            return IntentAnswer.No("The local models are already downloaded.");
        }

        lock (choices)
        {
            // A download that ended but whose end was not yet handled is settled first, so this one never erases its choice.
            SettleEndedDownload(models.Download);
            // Named before the download starts: a small set can verify before the start returns.
            var active = models.Active;
            promoteWhenVerified = target == active ? null : target;
            // A drive without room for the rest is refused before the first request, in the store's own sentence.
            if (models.TryStartDownload(target) is { } notStarted)
            {
                promoteWhenVerified = null;
                return IntentAnswer.No(notStarted);
            }

            saveRefusal = null;
        }

        ChoiceChanged?.Invoke();
        return new IntentAnswer(true, "The local models are downloading.");
    }

    private IntentAnswer Cancel(Intent intent)
    {
        if (intent.Arguments.Count != 0)
        {
            return IntentAnswer.No("Cancelling the download takes no arguments.");
        }

        if (Downloading is null)
        {
            return IntentAnswer.No("No download of the local models is running.");
        }

        lock (choices)
        {
            // A cancelled download never becomes this PC's set, even when its last file verifies as the cancel arrives.
            promoteWhenVerified = null;
        }

        models.CancelDownload();
        return new IntentAnswer(true, "The download of the local models was cancelled.");
    }

    private Task<IntentAnswer> StartRemoval(Intent intent)
    {
        if (!TryTarget(intent, out var target, out var refusal))
        {
            return Task.FromResult(refusal);
        }

        var running = Downloading;
        if (running is not null && running != target)
        {
            // A removal ends any download, so it waits for another set's to end rather than end it unasked.
            return Task.FromResult(IntentAnswer.No($"Wait for the {running.Name} download to end, or cancel it."));
        }

        if (running is null && !models.StateOf(target).IsOnDisk)
        {
            return Task.FromResult(IntentAnswer.No("No local model files are on this PC."));
        }

        lock (choices)
        {
            if (promoteWhenVerified == target)
            {
                promoteWhenVerified = null;
            }
        }

        removal = Task.Run(() => Remove(target));
        return removal;
    }

    private async Task<IntentAnswer> Choose(Intent intent)
    {
        if (intent.Arguments.Count != 1 || Built(intent.Arguments.GetValueOrDefault(SetArgument)) is not { } target)
        {
            return IntentAnswer.No("Choose Standard or High quality.");
        }

        if (!models.StateOf(target).IsReady && models.Sets.Any(set => set != target && models.StateOf(set).IsReady))
        {
            return IntentAnswer.No($"Download {target.Name} before choosing it.");
        }

        bool switched;
        lock (choices)
        {
            if (startup?.Update(saved => saved with { LocalModelSet = target.Id }) != true)
            {
                return IntentAnswer.No("The model set could not be saved on this PC. Nothing changed.");
            }

            // A newer choice than the download's: a download still running no longer becomes this PC's set when it ends.
            promoteWhenVerified = null;
            saveRefusal = null;
            switched = models.Active != target;
            engine.UseSet(target);
        }

        ChoiceChanged?.Invoke();
        if (switched)
        {
            // Answered once Directions has handled any change of readiness, so the answer follows the mode change.
            await directions.Drained().ConfigureAwait(false);
        }

        return new IntentAnswer(true, $"{target.Name} is this PC's model set.");
    }

    private IntentAnswer SetProcessing(Intent intent)
    {
        var value = intent.Arguments.Count == 1 ? intent.Arguments.GetValueOrDefault(ProcessingArgument) : null;
        if (value is not (AutomaticValue or ProcessorOnlyValue))
        {
            return IntentAnswer.No("Choose Automatic or Processor only.");
        }

        var processorOnly = value == ProcessorOnlyValue;
        lock (choices)
        {
            if (startup?.Update(saved => saved with { LocalProcessorOnly = processorOnly }) != true)
            {
                return IntentAnswer.No("The processing choice could not be saved on this PC. Nothing changed.");
            }

            engine.SetProcessing(processorOnly ? LocalProcessing.ProcessorOnly : LocalProcessing.Automatic);
        }

        return new IntentAnswer(true, "Saved for this PC. It applies when the local models next load.");
    }

    private IntentAnswer TryCard(Intent intent)
    {
        if (intent.Arguments.Count != 0)
        {
            return IntentAnswer.No("Trying the graphics card again takes no arguments.");
        }

        return engine.TryCardOnNextLoad()
            ? new IntentAnswer(true, "The next load under Automatic tries the graphics card once more.")
            : IntentAnswer.No("A new graphics-card attempt can be asked for only after Automatic has fallen back to the processor.");
    }

    // No set names the active one; otherwise the one set argument names a set this store serves.
    private bool TryTarget(Intent intent, out LocalModelSet target, out IntentAnswer refusal)
    {
        target = models.Active;
        refusal = IntentAnswer.No("Name Standard or High quality, or no set for the one in use.");
        if (intent.Arguments.Count == 0)
        {
            return true;
        }

        if (intent.Arguments.Count != 1 || Built(intent.Arguments.GetValueOrDefault(SetArgument)) is not { } named)
        {
            return false;
        }

        target = named;
        return true;
    }

    // A set the page may name: one of the built-in sets, as this store serves it. The startup file keeps no other.
    private LocalModelSet? Built(string? id) => LocalModelPresets.Named(id) is null ? null : models.Named(id);

    // A download that verified becomes this PC's set unless a newer choice came after it was started (G1, G24): the
    // engine serves it from the next utterance, and the recent conversation stays, since no engine was selected.
    private void PromoteVerifiedDownload()
    {
        bool settled;
        lock (choices)
        {
            settled = SettleEndedDownload(models.Download);
        }

        if (settled)
        {
            ChoiceChanged?.Invoke();
        }
    }

    // Under the choices' lock: true when the download a promotion waited for had ended, as attempt says, and was handled now.
    private bool SettleEndedDownload(LocalModelDownloadAttempt? attempt)
    {
        if (promoteWhenVerified is not { } target || attempt is not { Outcome: { } outcome } || attempt.Target != target)
        {
            return false;
        }

        promoteWhenVerified = null;
        if (outcome != LocalModelDownloadOutcome.Verified)
        {
            return true;
        }

        if (startup?.Update(saved => saved with { LocalModelSet = target.Id }) == true)
        {
            engine.UseSet(target);
        }
        else
        {
            // The verified files stay; the set in use and the saved choice stay as they were.
            saveRefusal = PromotionNotSaved;
        }

        return true;
    }

    private async Task<IntentAnswer> Remove(LocalModelSet set)
    {
        try
        {
            var removed = await engine.RemoveModelsAsync(set).ConfigureAwait(false);
            // Answered once Directions has handled the engine no longer being ready, so the answer follows the mode change.
            await directions.Drained().ConfigureAwait(false);
            return removed
                ? new IntentAnswer(true, "The local models were removed.")
                : IntentAnswer.No(LocalModels.RemovalRefused);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return IntentAnswer.No("The local models could not be removed.");
        }
    }
}
