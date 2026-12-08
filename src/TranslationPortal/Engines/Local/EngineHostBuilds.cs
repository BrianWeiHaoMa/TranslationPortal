namespace TranslationPortal.Engines;

/// <summary>Where the local models run once a load has settled its build, as the Local card says it.</summary>
public enum LocalModelsHardware
{
    /// <summary>Recognition, and translation when loaded, on the CUDA 12 builds.</summary>
    GraphicsCard,

    /// <summary>On the CPU builds after a load with the card allowed and a CUDA device found did not serve on it.</summary>
    ProcessorAfterCardFailed,

    /// <summary>On the CPU builds because no CUDA device was found to try.</summary>
    ProcessorWithoutCard,
}

/// <summary>
/// The run's memory of which native builds the engine hosts load (Composition Engines): the card's CUDA 12 builds are
/// tried until a load made with the card allowed is known not to have served on the card; from then on, until
/// TranslationPortal exits, every host loads the CPU builds without trying the card. It also keeps where the last load
/// that served placed the models.
/// </summary>
internal sealed class EngineHostBuilds
{
    private readonly object gate = new();
    private volatile bool cpuOnly;
    private bool cardFound = true;
    private LocalModelsHardware? runningOn;

    /// <summary>Whether the next host may try the card.</summary>
    internal bool CardAllowed => !cpuOnly;

    /// <summary>The host's arguments under the run's choice.</summary>
    internal IReadOnlyList<string> HostArguments => cpuOnly ? [EngineHostWire.CpuBuildsOnly] : [];

    /// <summary>Where the last load that served placed the models; null before any did.</summary>
    internal LocalModelsHardware? RunningOn
    {
        get
        {
            lock (gate)
            {
                return runningOn;
            }
        }
    }

    /// <summary>Raised, on the loading thread, when <see cref="RunningOn"/> changes.</summary>
    internal event Action? RunningOnChanged;

    /// <summary>
    /// The CPU builds serve for the rest of the run; never undone. <paramref name="answer"/> is the card load's answer, or
    /// null when its host exited before answering, which only a CUDA error is expected to cause (S10).
    /// </summary>
    internal void SettleOnCpu(EngineHostAnswer? answer)
    {
        lock (gate)
        {
            cardFound = answer?.CardFound ?? true;
            cpuOnly = true;
        }
    }

    /// <summary>A load has served, on the card when <paramref name="onCard"/>.</summary>
    internal void Served(bool onCard)
    {
        bool changed;
        lock (gate)
        {
            var now = onCard ? LocalModelsHardware.GraphicsCard
                : cardFound ? LocalModelsHardware.ProcessorAfterCardFailed
                : LocalModelsHardware.ProcessorWithoutCard;
            changed = runningOn != now;
            runningOn = now;
        }

        if (changed)
        {
            RunningOnChanged?.Invoke();
        }
    }

    /// <summary>
    /// Whether a load answered <paramref name="answer"/> served on the card: recognition, and translation when it was
    /// asked to load, each on the CUDA 12 build. A failed load did not, nor one whose host exited before answering (null).
    /// </summary>
    internal static bool ServedOnCard(EngineHostAnswer? answer, bool translationAsked) =>
        answer is { Cause: null } && answer.RecognitionBuild == EngineHostWire.Builds.Card
        && (!translationAsked || answer.TranslationBuild == EngineHostWire.Builds.Card);
}
