using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// Runs each cloud provider's key changes, one at a time per provider, away from the window and Directions threads. Each
/// intent names the engine whose key it is; one naming no registered provider is refused and touches no key (G3).
/// </summary>
internal sealed class CloudKeyIntents(
    IReadOnlyDictionary<EngineName, ICloudKeyControls> controls, DirectionsPart directions, SettingsIntents saves)
{
    public const string EnterName = "enter-cloud-key";
    public const string ReplaceName = "replace-cloud-key";
    public const string RetryName = "retry-cloud-key";
    public const string CheckName = "check-cloud-key";
    public const string RemoveName = "remove-cloud-key";

    private const string NoProvider = "Name the cloud provider whose API key this is. Nothing was changed.";

    // The change running and the last answer, by provider: changed on the window's thread, read at shutdown too.
    private readonly Dictionary<EngineName, Task<IntentAnswer>> pending = [];
    private readonly Dictionary<EngineName, IntentAnswer> feedback = [];

    public static bool Handles(string name) => name is EnterName or ReplaceName or RetryName or CheckName or RemoveName;

    /// <summary>Each provider whose key the window can change, in the registry's order.</summary>
    public IEnumerable<EngineName> Providers => controls.Keys.Order();

    /// <summary>The key state message of <paramref name="engine"/>: never more of the key than its last four characters (G3).</summary>
    public string StateMessage(EngineName engine)
    {
        lock (pending)
        {
            return EngineMessages.CloudKey(engine, controls[engine].KeyStatus, pending.ContainsKey(engine), feedback.GetValueOrDefault(engine));
        }
    }

    /// <summary>Each provider whose readiness differs between <paramref name="before"/> and <paramref name="after"/> (G21).</summary>
    public IEnumerable<EngineName> ReadinessMoved(DirectionsView? before, DirectionsView after) => Providers.Where(engine =>
        before?.Profiles.Engines.FirstOrDefault(item => item.Engine == engine)
            != after.Profiles.Engines.FirstOrDefault(item => item.Engine == engine));

    /// <summary>The engine <paramref name="intent"/> names, or the refusal it gets before any key is touched.</summary>
    public (EngineName Engine, IntentAnswer? Refusal) Judge(Intent intent)
    {
        if (!EngineNames.TryParse(intent.Arguments.GetValueOrDefault("engine"), out var engine) || !controls.ContainsKey(engine))
        {
            return (default, IntentAnswer.No(NoProvider));
        }

        lock (pending)
        {
            return pending.ContainsKey(engine)
                ? (engine, IntentAnswer.No($"Wait for the current {Label(engine)} key change to finish."))
                : (engine, null);
        }
    }

    // The window owns the pending slot until it delivers the result, including across page recovery.
    public Task<IntentAnswer> Start(EngineName engine, Intent intent)
    {
        var engineChoiceVersion = saves.EngineChoiceVersion;
        lock (pending)
        {
            feedback.Remove(engine);
            var change = Task.Run(() => Change(engine, intent, engineChoiceVersion));
            pending[engine] = change;
            return change;
        }
    }

    public void Complete(EngineName engine, IntentAnswer answer)
    {
        lock (pending)
        {
            pending.Remove(engine);
            feedback[engine] = answer;
        }
    }

    public void WaitForCompletion()
    {
        Task<IntentAnswer>[] running;
        lock (pending)
        {
            running = [.. pending.Values];
        }

        foreach (var change in running)
        {
            change.GetAwaiter().GetResult();
        }
    }

    private static string Label(EngineName engine) => EngineRegistry.Describe(engine).Label;

    private async Task<IntentAnswer> Change(EngineName engine, Intent intent, long engineChoiceVersion)
    {
        try
        {
            var keys = controls[engine];
            var result = intent.Name switch
            {
                EnterName or ReplaceName => await Enter(engine, keys, intent, engineChoiceVersion).ConfigureAwait(false),
                RetryName => await Retry(engine, keys, intent.Arguments).ConfigureAwait(false),
                CheckName => await Recheck(engine, keys, intent.Arguments).ConfigureAwait(false),
                RemoveName => await Remove(engine, keys, intent.Arguments).ConfigureAwait(false),
                _ => IntentAnswer.No(NoProvider),
            };

            // A replacement must not make the engine ready again before Directions handles a removal.
            await directions.Drained().ConfigureAwait(false);
            return result;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return IntentAnswer.No($"The {Label(engine)} key change could not be completed.");
        }
    }

    private static async Task<IntentAnswer> Retry(EngineName engine, ICloudKeyControls keys, IReadOnlyDictionary<string, string> arguments)
    {
        if (arguments.Count != 1 || !keys.KeyStatus.IsUnreadable)
        {
            return IntentAnswer.No("Retry reads only an unreadable saved key.");
        }

        return await keys.RetryReadAsync().ConfigureAwait(false)
            ? new(true, $"The saved {Label(engine)} key is readable again.")
            : IntentAnswer.No($"Still can't read the saved {Label(engine)} key. Retry, replace or remove it.");
    }

    private async Task<IntentAnswer> Enter(EngineName engine, ICloudKeyControls keys, Intent intent, long engineChoiceVersion)
    {
        var arguments = intent.Arguments;
        var replace = intent.Name == ReplaceName;
        if (keys.KeyStatus.IsUnreadable != replace)
        {
            return IntentAnswer.No("Check the saved key status in Engines before replacing it.");
        }

        var description = EngineRegistry.Describe(engine);
        var (label, maker) = (description.Label, description.Provider!.Maker);
        if (arguments.Count != 2 || !arguments.TryGetValue("key", out var candidate))
        {
            return IntentAnswer.No($"Enter a {label} API key.");
        }

        var result = await keys.EnterKeyAsync(candidate, replace).ConfigureAwait(false);
        IntentAnswer answer = (result.Check, result.Change) switch
        {
            (CloudKeyCheckResult.Accepted, CloudKeyChange.Saved) => new(true, $"{label} accepted the API key. The key was saved."),
            (CloudKeyCheckResult.Accepted, CloudKeyChange.SaveFailed) => IntentAnswer.No($"{label} accepted the API key, but the key could not be saved."),
            (CloudKeyCheckResult.Unchecked, CloudKeyChange.Saved) => new(true, $"The API key was saved as unchecked. {label} could not confirm it."),
            (CloudKeyCheckResult.Unchecked, CloudKeyChange.SaveFailed) => IntentAnswer.No($"{label} could not check the API key, and the key could not be saved."),
            (CloudKeyCheckResult.Rejected, CloudKeyChange.Removed) => IntentAnswer.No($"{label} rejected the saved API key. The key was removed."),
            (CloudKeyCheckResult.Rejected, CloudKeyChange.RemovalFailed) => IntentAnswer.No($"{label} rejected the saved API key, but the key could not be removed."),
            (CloudKeyCheckResult.Rejected, _) => IntentAnswer.No($"{maker} rejected this key, so it was not saved. {description.Provider.RejectedKeyHelp}"),
            _ => IntentAnswer.No($"Enter a {label} API key without spaces."),
        };

        if (result.Change == CloudKeyChange.Saved)
        {
            var selection = await saves.SelectProviderForSavedKey(engine, engineChoiceVersion).ConfigureAwait(false);
            if (!selection.Accepted)
            {
                return IntentAnswer.No($"{answer.Reason} {selection.Reason}");
            }

            // Said only when the save did select the provider; an engine that stays selected is not claimed changed.
            if (selection.Reason is { Length: > 0 })
            {
                return answer with { Reason = $"{answer.Reason} {selection.Reason}" };
            }
        }

        return answer;
    }

    private static async Task<IntentAnswer> Recheck(EngineName engine, ICloudKeyControls keys, IReadOnlyDictionary<string, string> arguments)
    {
        if (keys.KeyStatus.IsUnreadable)
        {
            return IntentAnswer.No(LackWords.UnreadableKey(Label(engine)).Remedy);
        }

        var description = EngineRegistry.Describe(engine);
        var (label, maker) = (description.Label, description.Provider!.Maker);
        if (arguments.Count != 1)
        {
            return IntentAnswer.No($"Checking the {label} API key again takes nothing but its engine.");
        }

        // The stored key is checked where it is kept; the page never sends it back, and a rejection never removes it (G3).
        var result = await keys.RecheckKeyAsync().ConfigureAwait(false);
        return result switch
        {
            null => IntentAnswer.No($"No unchecked {label} API key is stored."),
            { Check: CloudKeyCheckResult.Accepted, Change: CloudKeyChange.Saved } => new(true, $"{maker} accepted the API key. It is now checked."),
            { Check: CloudKeyCheckResult.Accepted } => IntentAnswer.No($"{maker} accepted the API key, but its checked mark could not be saved. The key stays stored as unchecked."),
            { Check: CloudKeyCheckResult.Rejected } => IntentAnswer.No($"{maker} rejected the stored key. It stays stored as unchecked until you replace or remove it. {description.Provider.RejectedKeyHelp}"),
            _ => IntentAnswer.No($"{maker} could not confirm the key. It stays stored as unchecked."),
        };
    }

    private static async Task<IntentAnswer> Remove(EngineName engine, ICloudKeyControls keys, IReadOnlyDictionary<string, string> arguments)
    {
        var label = Label(engine);
        if (arguments.Count != 1)
        {
            return IntentAnswer.No($"Removing the {label} API key takes nothing but its engine.");
        }

        return await keys.RemoveKeyAsync().ConfigureAwait(false)
            ? new(true, $"The {label} API key was removed.")
            : IntentAnswer.No($"The {label} API key could not be removed.");
    }
}
