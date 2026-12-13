using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>Every state a store told its listeners, in order.</summary>
internal sealed class HeardModelStates
{
    private readonly object gate = new();
    private readonly List<LocalModelsState> states = [];
    private int waited;

    public HeardModelStates(LocalModels models) => models.Changed += state =>
    {
        lock (gate)
        {
            states.Add(state);
            Monitor.PulseAll(gate);
        }
    };

    public IReadOnlyList<LocalModelsState> All
    {
        get
        {
            lock (gate)
            {
                return [.. states];
            }
        }
    }

    public void WaitUntilHeard(LocalModelsState expected) =>
        ObservedChange.Wait(gate, () => states.Count > 0 && states[^1] == expected, "The listeners were not told the state.");

    public void WaitUntilHeard(Func<LocalModelsState, bool> told) =>
        ObservedChange.Wait(gate, () => states.Any(told), "The listeners were not told such a state.");

    /// <summary>Waits until the next download heard since the last wait has ended.</summary>
    public void WaitUntilEnded()
    {
        ObservedChange.Wait(gate, () => NextEnd() >= 0, "The download did not end.");
        lock (gate)
        {
            waited = NextEnd() + 1;
        }
    }

    // The index of the first state told after a running one since the last wait that has no download running.
    private int NextEnd()
    {
        var running = states.FindIndex(waited, state => state.ArrivedBytes is not null);
        return running < 0 ? -1 : states.FindIndex(running, state => state.ArrivedBytes is null);
    }
}
