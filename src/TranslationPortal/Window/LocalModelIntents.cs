using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The page's intents on the local models (G2): download, cancel the download, and remove. Each is judged against what
/// the models' store says; one that does not fit it is refused and changes nothing. A removal runs away from the window
/// and Directions threads, one at a time, through the local engine's one removal.
/// </summary>
internal sealed class LocalModelIntents(LocalEngine engine, DirectionsPart directions)
{
    internal const string DownloadName = "download-local-models";
    internal const string CancelName = "cancel-local-models-download";
    internal const string RemoveName = "remove-local-models";

    private readonly LocalModels models = engine.Models;
    private Task<IntentAnswer>? removal;

    public LocalModelsState State => models.State;

    public bool IsRemoving => Volatile.Read(ref removal) is not null;

    /// <summary>The bytes of the model files on the disk, verified and partial, which a stopped download keeps for the next one.</summary>
    public long KeptBytes => models.KeptBytes;

    /// <summary>The bytes free on the models' drive, read now; null when Windows cannot say.</summary>
    public long? FreeBytes => models.FreeBytes;

    /// <summary>Where the last load that served placed the models; null before any did.</summary>
    internal LocalModelsHardware? RunningOn => engine.ComputePolicy.LastLoad;

    /// <summary>
    /// Raised at every change of <see cref="State"/>, on a pool thread, and at every change of the local engine's
    /// processing policy, <see cref="RunningOn"/> among it: a load settles where no change of the models' files would tell the page.
    /// </summary>
    public event Action Changed
    {
        add
        {
            models.Changed += _ => value();
            engine.ComputePolicyChanged += value;
        }

        remove => throw new NotSupportedException("The window listens for the run.");
    }

    public static bool Handles(string name) => name is DownloadName or CancelName or RemoveName;

    // The window owns the removal slot until it delivers the result, including across page recovery.
    public Task<IntentAnswer> Start(Intent intent)
    {
        if (intent.Arguments.Count != 0)
        {
            return Task.FromResult(IntentAnswer.No("The local model controls take no arguments."));
        }

        if (IsRemoving)
        {
            return Task.FromResult(IntentAnswer.No("Wait for the local models to be removed."));
        }

        var state = models.State;
        var downloading = state.ArrivedBytes is not null;
        switch (intent.Name)
        {
            case DownloadName when downloading:
                return Task.FromResult(IntentAnswer.No("The local models are already downloading."));
            case DownloadName when state.IsReady:
                return Task.FromResult(IntentAnswer.No("The local models are already downloaded."));
            case DownloadName:
                // A drive without room for the rest is refused before the first request, in the store's own sentence.
                return Task.FromResult(models.TryStartDownload() is { } refusal
                    ? IntentAnswer.No(refusal)
                    : new IntentAnswer(true, "The local models are downloading."));
            case CancelName when !downloading:
                return Task.FromResult(IntentAnswer.No("No download of the local models is running."));
            case CancelName:
                models.CancelDownload();
                return Task.FromResult(new IntentAnswer(true, "The download of the local models was cancelled."));
            case RemoveName when !state.IsOnDisk && !downloading:
                return Task.FromResult(IntentAnswer.No("No local model files are on this PC."));
            default:
                removal = Task.Run(Remove);
                return removal;
        }
    }

    // Only the removal that answered frees the slot: a download answer delivered late must not free a removal started since.
    public void Complete(Task<IntentAnswer> answered) => Interlocked.CompareExchange(ref removal, null, answered);

    public void WaitForCompletion() => Volatile.Read(ref removal)?.GetAwaiter().GetResult();

    private async Task<IntentAnswer> Remove()
    {
        try
        {
            var removed = await engine.RemoveModelsAsync().ConfigureAwait(false);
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
