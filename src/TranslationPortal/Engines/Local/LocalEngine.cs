using System.Collections.Frozen;

namespace TranslationPortal.Engines;

/// <summary>
/// The local engine (Composition Engines): ready exactly while its active model set is downloaded, as <see cref="LocalModels"/>
/// says, offering English, Japanese, Mandarin Chinese and Spanish (P3). Its steps run in the engine host
/// (<see cref="LocalEngineHost"/>).
/// </summary>
public sealed class LocalEngine : IEngine, IEngineReloads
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
        var files = HostModelsOf(models);
        host = new LocalEngineHost(hostPath, files.Recognition, files.Translation, contain, abandonGrace, files.Voice);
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

    // Off the caller's thread inside host.Recognize: samples are encoded and written there, and answers are delivered in
    // host completion order so Directions receives an earlier incoming recognition before a later outgoing one.
    public Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon) =>
        IsReady ? host.Recognize(samples, language, abandon) : Task.FromResult(StepResult<string>.Failed(NotDownloaded));

    // Off the caller's thread inside host.Translate, preserving host completion order.
    public Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon) =>
        IsReady
            ? host.Translate(text, from, to, context, conversation, abandon)
            : Task.FromResult(StepResult<string>.Failed(NotDownloaded));

    // Off the caller's thread inside host.Synthesize. The voice model runs on the processor in every build, so
    // synthesis says no placement. Kokoro takes no delivery, so a style is not used; it takes a speed factor (S11).
    public Task<StepResult<SynthesizedClip>> Synthesize(
        string text, Language language, string voice, CancellationToken abandon, string style = "", VoiceSpeed speed = VoiceSpeed.Normal) =>
        IsReady
            ? host.Synthesize(text, language, voice, speed, abandon)
            : Task.FromResult(StepResult<SynthesizedClip>.Failed(NotDownloaded));

    /// <summary>This PC's processing preference, where the last load ran, and the graphics-card attempt (G2).</summary>
    internal LocalComputePolicy ComputePolicy => host.Policy;

    /// <summary>Raised, on the thread that made it, after any change of <see cref="ComputePolicy"/>.</summary>
    internal event Action? ComputePolicyChanged
    {
        add => host.PolicyChanged += value;
        remove => host.PolicyChanged -= value;
    }

    /// <summary>Hosts load under <paramref name="preference"/> from the next load on; a running host is left as it is. False when unchanged.</summary>
    internal bool SetProcessing(LocalProcessing preference) => host.Prefer(preference);

    /// <summary>Asks for one new graphics-card attempt at the next load under Automatic; false when none can be asked for now (G2).</summary>
    internal bool TryCardOnNextLoad() => host.TryCardOnNextLoad();

    /// <summary>
    /// Serves from <paramref name="set"/> from now on: readiness follows its files at once, and the next host loads them.
    /// The serving host keeps serving the steps it holds, and those started before <see cref="Reload"/>; a switch to the
    /// set already active does nothing.
    /// </summary>
    internal void UseSet(LocalModelSet set)
    {
        if (models.Active == set)
        {
            return;
        }

        models.Activate(set);
        host.Retarget(HostModelsOf(models));
        // Readiness follows at once, so no step started after the switch passes on the earlier set's readiness.
        OnModelsChanged(models.StateOf(set));
    }

    /// <summary>Whether the serving host holds another set's files than the active set's.</summary>
    public bool SetSwitchPending => host.SetSwitchPending;

    /// <summary>Whether the serving host holds another set's files, or other builds, than the next load would.</summary>
    public bool ReloadPending => ComputePolicy.ReloadPending;

    /// <summary>
    /// After <see cref="UseSet"/>: the active set loads in a new host, started at once, so the next step need not start
    /// it, though only once the serving one has answered the steps it holds and exited.
    /// </summary>
    public void Reload()
    {
        if (host.Reload())
        {
            _ = Prepare(CancellationToken.None);
        }
    }

    public event Action? ReloadsChanged
    {
        add => host.PolicyChanged += value;
        remove => host.PolicyChanged -= value;
    }

    /// <summary>
    /// The one removal of the active set's models (State Models): ends every engine host first, because Windows refuses
    /// to delete a file a host has open, then deletes the files and waits until the result is told, readiness included;
    /// no host starts in between. False when a host had not exited in time, in which case nothing is deleted, or when
    /// Windows refused a deletion; the engine is then as the remaining files make it.
    /// </summary>
    public Task<bool> RemoveModelsAsync() => RemoveModelsAsync(models.Active);

    /// <summary>
    /// Removes <paramref name="set"/>'s models as <see cref="LocalModels.RemoveAsync(LocalModelSet)"/> does. Only removing
    /// the active set ends the hosts first; another set's files are none a host holds open.
    /// </summary>
    internal async Task<bool> RemoveModelsAsync(LocalModelSet set)
    {
        await removals.WaitAsync().ConfigureAwait(false);
        try
        {
            // A host still serving the earlier set's files may hold this set's open: then it ends first, as for the active set.
            if (set != models.Active && !host.HoldsOtherFiles)
            {
                var removedInactive = await models.RemoveAsync(set).ConfigureAwait(false);
                await models.Told.ConfigureAwait(false);
                return removedInactive;
            }

            var ended = await host.EndForRemoval().ConfigureAwait(false);
            try
            {
                // A host still running may hold a file open, so nothing is deleted under it.
                var removed = ended && await models.RemoveAsync(set).ConfigureAwait(false);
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

    /// <summary>Ends every engine host still running and lets none start; readiness is no longer followed. A second call does nothing.</summary>
    public void Shutdown()
    {
        models.Changed -= OnModelsChanged;
        host.Shutdown();
    }

    private static HostModels HostModelsOf(LocalModels models) => new(
        models.RecognitionModelPath ?? throw new ArgumentException("The manifest names no recognition model.", nameof(models)),
        models.TranslationModelPath, new(models.VoiceModelPath, models.VoicePaths));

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
