using System.Collections.Frozen;

namespace TranslationPortal.Engines;

/// <summary>
/// The local engine (Composition Engines): ready exactly while the models are downloaded, as <see cref="LocalModels"/>
/// says, offering English, Japanese, Mandarin Chinese and Spanish (P3). Its steps run in the engine host
/// (<see cref="LocalEngineHost"/>).
/// </summary>
public sealed class LocalEngine : IEngine
{
    internal static readonly StepFailure NotDownloaded = new(FailureCause.EngineError, "The local models are not downloaded.");

    private static readonly FrozenSet<Language> Offered =
        new[] { Language.English, Language.Japanese, Language.MandarinChinese, Language.Spanish }.ToFrozenSet();

    private readonly LocalModels models;
    private readonly LocalEngineHost host;
    private readonly object gate = new();
    private readonly SemaphoreSlim removals = new(1);
    private bool ready;

    /// <param name="models">The one store of the models; its said state decides readiness.</param>
    /// <param name="hostPath">The engine host's executable.</param>
    /// <param name="contain">Run once, before the first host starts (S5, S13).</param>
    /// <param name="abandonGrace">How long an abandoned step may take to stop before its host is replaced.</param>
    internal LocalEngine(LocalModels models, string hostPath, Action contain, TimeSpan? abandonGrace = null)
    {
        this.models = models;
        host = new LocalEngineHost(
            hostPath, models.RecognitionModelPath ?? throw new ArgumentException("The manifest names no recognition model.", nameof(models)),
            models.TranslationModelPath, contain, abandonGrace, new(models.VoiceModelPath, models.VoicePaths));
        models.Changed += OnModelsChanged;
        lock (gate)
        {
            ready = models.State.IsReady;
        }
    }

    public EngineName Name => EngineName.Local;

    /// <summary>The run's memory of which native builds the engine hosts load.</summary>
    internal EngineHostBuilds HostBuilds => host.Builds;

    /// <summary>The one store of the models this engine reads.</summary>
    internal LocalModels Models => models;

    public bool IsReady
    {
        get
        {
            lock (gate)
            {
                return ready;
            }
        }
    }

    public event Action? ReadinessChanged;

    public IReadOnlySet<Language> Languages => Offered;

    public IReadOnlyList<string> Voices(Language language) => LocalVoices.Of(language);

    public string DefaultVoice(Language language) => LocalVoices.DefaultOf(language);

    public Task<StepFailure?> Prepare(CancellationToken abandon)
    {
        if (abandon.IsCancellationRequested)
        {
            return Task.FromCanceled<StepFailure?>(abandon);
        }

        return IsReady ? Task.Run(() => host.Prepare(abandon)) : Task.FromResult<StepFailure?>(NotDownloaded);
    }

    // Off the caller's thread: the samples are encoded and written to the host there.
    public Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon) =>
        IsReady ? Task.Run(() => Placed(host.Recognize(samples, language, abandon))) : Task.FromResult(StepResult<string>.Failed(NotDownloaded));

    // Off the caller's thread, as recognition is: the request is written to the host there.
    public Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon) =>
        IsReady
            ? Task.Run(() => Placed(host.Translate(text, from, to, context, conversation, abandon)))
            : Task.FromResult(StepResult<string>.Failed(NotDownloaded));

    // Off the caller's thread, as the other steps are. The voice model runs on the processor in every build, so
    // synthesis says no placement.
    public Task<StepResult<SynthesizedClip>> Synthesize(string text, Language language, string voice, CancellationToken abandon) =>
        IsReady
            ? Task.Run(() => host.Synthesize(text, language, voice, abandon))
            : Task.FromResult(StepResult<SynthesizedClip>.Failed(NotDownloaded));

    // Recognition and translation run where the load that served them placed the models, read as the step ends.
    private async Task<StepResult<string>> Placed(Task<StepResult<string>> step)
    {
        var result = await step.ConfigureAwait(false);
        return result.Failure is null ? result with { ServedOn = host.Builds.RunningOn } : result;
    }

    /// <summary>
    /// The one removal of the models (State Models): ends every engine host first, because Windows refuses to delete a
    /// file a host has open, then deletes the files and waits until the result is told, readiness included; no host
    /// starts in between. False when Windows refused a deletion; the engine is then as the remaining files make it.
    /// </summary>
    public async Task<bool> RemoveModelsAsync()
    {
        await removals.WaitAsync().ConfigureAwait(false);
        try
        {
            await host.EndForRemoval().ConfigureAwait(false);
            try
            {
                var removed = await models.RemoveAsync().ConfigureAwait(false);
                await models.Told.ConfigureAwait(false);
                return removed;
            }
            finally
            {
                host.AllowStarts();
            }
        }
        finally
        {
            removals.Release();
        }
    }

    /// <summary>
    /// Releases the models once Directions no longer needs this engine: the engine host ends without a wait, and the
    /// next preparation or step loads them in a new one.
    /// </summary>
    internal void Release() => host.Release();

    /// <summary>Ends the engine host and lets none start; readiness is no longer followed. A second call does nothing.</summary>
    public void Shutdown()
    {
        models.Changed -= OnModelsChanged;
        host.Shutdown();
    }

    // Judged from the state told, never re-read: a removal then a fast download must still reach Directions as two changes.
    private void OnModelsChanged(LocalModelsState state)
    {
        lock (gate)
        {
            if (ready == state.IsReady)
            {
                return;
            }

            ready = state.IsReady;
        }

        ReadinessChanged?.Invoke();
    }
}
