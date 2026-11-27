namespace TranslationPortal.Engines;

/// <summary>
/// The run's memory of which native builds the engine hosts load (Composition Engines): the card's CUDA 12 builds are
/// tried until a load made with the card allowed is known not to have served on the card; from then on, until
/// TranslationPortal exits, every host loads the CPU builds without trying the card.
/// </summary>
internal sealed class EngineHostBuilds
{
    private volatile bool cpuOnly;

    /// <summary>Whether the next host may try the card.</summary>
    internal bool CardAllowed => !cpuOnly;

    /// <summary>The host's arguments under the run's choice.</summary>
    internal IReadOnlyList<string> HostArguments => cpuOnly ? [EngineHostWire.CpuBuildsOnly] : [];

    /// <summary>The CPU builds serve for the rest of the run; never undone.</summary>
    internal void SettleOnCpu() => cpuOnly = true;

    /// <summary>
    /// Whether a load answered <paramref name="answer"/> served on the card: recognition, and translation when it was
    /// asked to load, each on the CUDA 12 build. A failed load did not, nor one whose host exited before answering (null).
    /// </summary>
    internal static bool ServedOnCard(EngineHostAnswer? answer, bool translationAsked) =>
        answer is { Cause: null } && answer.RecognitionBuild == EngineHostWire.Builds.Card
        && (!translationAsked || answer.TranslationBuild == EngineHostWire.Builds.Card);
}
