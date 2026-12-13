namespace TranslationPortal.Engines;

/// <summary>Where the local models ran once a load settled its build, as the Local card and the transcript say it.</summary>
public enum LocalModelsHardware
{
    /// <summary>Recognition, and translation when loaded, on the CUDA 12 builds.</summary>
    GraphicsCard,

    /// <summary>On the CPU builds after a load with the card allowed and a CUDA device found did not serve on it.</summary>
    ProcessorAfterCardFailed,

    /// <summary>On the CPU builds because no CUDA device was found to try.</summary>
    ProcessorWithoutCard,

    /// <summary>On the CPU builds because this PC's preference is Processor only (G2).</summary>
    ProcessorByChoice,
}

/// <summary>This PC's local processing preference (G2): Automatic tries the graphics card first.</summary>
public enum LocalProcessing
{
    Automatic,
    ProcessorOnly,
}

/// <summary>
/// The local engine's processing as the Local card shows it (G2): the saved preference, where the last successful load
/// ran, whether one new graphics-card attempt can be asked for, whether one is asked for, and whether a running host
/// loaded other files or builds than the next load would.
/// </summary>
public sealed record LocalComputePolicy(LocalProcessing Preference, LocalModelsHardware? LastLoad, bool CanRetryCard, bool RetryArmed, bool ReloadPending);

/// <summary>
/// What one host was started with, taken at once at its launch: whether it may try the card, its arguments, where it runs
/// unless a card load serves, and the request for a new graphics-card attempt it carries out, if any (0 for none).
/// </summary>
internal sealed record HostLaunch(bool CardAllowed, IReadOnlyList<string> HostArguments, LocalModelsHardware ExpectedPlacement, long RetryRequest)
{
    internal bool ConsumedRetry => RetryRequest != 0;
}

/// <summary>
/// The run's memory of which native builds the engine hosts load (Composition Engines). Under Processor only every host
/// loads the CPU builds. Under Automatic the CUDA 12 builds are tried until a load made with the card allowed is known not
/// to have served on it, or serving hosts on the card have exited unexpectedly <see cref="CardExitsBeforeFallback"/>
/// times; from then on hosts load the CPU builds until the user asks for one new attempt, which the next card load
/// carries out and whose failure restores the fallback. It also keeps where the last load that served ran.
/// </summary>
internal sealed class EngineHostBuilds
{
    /// <summary>The small fixed number of unexpected exits of serving card hosts after which the processor serves.</summary>
    internal const int CardExitsBeforeFallback = 2;

    private readonly object gate = new();
    private LocalProcessing preference;
    private bool failedCardLatched;
    private bool cardFound = true;
    private long retryArmed;
    private long retryRequests;
    private int cardExits;
    private LocalModelsHardware? lastLoad;

    /// <summary>Whether the next host may try the card.</summary>
    internal bool CardAllowed
    {
        get
        {
            lock (gate)
            {
                return NextCardAllowed();
            }
        }
    }

    /// <summary>The ticket of the host about to start, taken atomically under this PC's preference and the run's fallback.</summary>
    internal HostLaunch Launch()
    {
        lock (gate)
        {
            var card = NextCardAllowed();
            var placement = card ? LocalModelsHardware.GraphicsCard
                : preference == LocalProcessing.ProcessorOnly ? LocalModelsHardware.ProcessorByChoice
                : cardFound ? LocalModelsHardware.ProcessorAfterCardFailed
                : LocalModelsHardware.ProcessorWithoutCard;
            return new HostLaunch(card, card ? [] : [EngineHostWire.CpuBuildsOnly], placement, card ? retryArmed : 0);
        }
    }

    /// <summary>The preference for every host launched from now on; false when it was already so. Processor only cancels an asked attempt.</summary>
    internal bool Prefer(LocalProcessing next)
    {
        lock (gate)
        {
            if (preference == next)
            {
                return false;
            }

            preference = next;
            if (next == LocalProcessing.ProcessorOnly)
            {
                retryArmed = 0;
            }

            return true;
        }
    }

    /// <summary>Asks for one new graphics-card attempt at the next load; false unless Automatic has fallen back and none is asked for yet.</summary>
    internal bool TryCardOnNextLoad()
    {
        lock (gate)
        {
            if (!CanRetryCard())
            {
                return false;
            }

            retryArmed = ++retryRequests;
            // The attempt starts the count of unexpected exits again.
            cardExits = 0;
            return true;
        }
    }

    /// <summary>
    /// The CPU builds serve from now on, until a new attempt is asked for. <paramref name="answer"/> is the card load's
    /// answer, or null when its host exited before answering, which only a CUDA error is expected to cause (S10).
    /// </summary>
    internal void SettleOnCpu(HostLaunch launch, EngineHostAnswer? answer)
    {
        lock (gate)
        {
            cardFound = answer?.CardFound ?? true;
            failedCardLatched = true;
            EndAttempt(launch);
        }
    }

    /// <summary>A load by the host started with <paramref name="launch"/> has served, on the card when <paramref name="onCard"/>; where it runs.</summary>
    internal LocalModelsHardware Served(HostLaunch launch, bool onCard)
    {
        lock (gate)
        {
            var placement = onCard ? LocalModelsHardware.GraphicsCard : launch.ExpectedPlacement;
            if (onCard && launch.ConsumedRetry)
            {
                failedCardLatched = false;
            }

            EndAttempt(launch);
            lastLoad = placement;
            return placement;
        }
    }

    /// <summary>A host that had loaded exited without this process ending it; one that may use the card counts toward the fallback.</summary>
    internal void HostExitedUnexpectedly(HostLaunch launch)
    {
        lock (gate)
        {
            if (launch.CardAllowed && ++cardExits >= CardExitsBeforeFallback)
            {
                failedCardLatched = true;
            }
        }
    }

    /// <summary>
    /// The policy as it stands, with <paramref name="current"/> the launch of the host now serving or loading, if any,
    /// and <paramref name="otherFiles"/> whether it loads other files than the next host will.
    /// </summary>
    internal LocalComputePolicy Snapshot(HostLaunch? current, bool otherFiles)
    {
        lock (gate)
        {
            var reload = current is not null && (otherFiles || current.CardAllowed != NextCardAllowed());
            return new LocalComputePolicy(preference, lastLoad, CanRetryCard(), retryArmed != 0, reload);
        }
    }

    /// <summary>
    /// Whether a load answered <paramref name="answer"/> served on the card: recognition, and translation when it was
    /// asked to load, each on the CUDA 12 build. A failed load did not, nor one whose host exited before answering (null).
    /// </summary>
    internal static bool ServedOnCard(EngineHostAnswer? answer, bool translationAsked) =>
        answer is { Cause: null } && answer.RecognitionBuild == EngineHostWire.Builds.Card
        && (!translationAsked || answer.TranslationBuild == EngineHostWire.Builds.Card);

    // Under the gate.
    private bool NextCardAllowed() => preference == LocalProcessing.Automatic && (!failedCardLatched || retryArmed != 0);

    private bool CanRetryCard() => preference == LocalProcessing.Automatic && failedCardLatched && retryArmed == 0;

    // Under the gate. A settled load carried out the attempt it took; a newer request, asked for since, stays asked for.
    private void EndAttempt(HostLaunch launch)
    {
        if (launch.ConsumedRetry && retryArmed == launch.RetryRequest)
        {
            retryArmed = 0;
        }
    }
}
