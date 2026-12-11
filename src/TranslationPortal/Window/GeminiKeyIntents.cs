using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>Runs one Gemini credential change at a time, away from the window and Directions threads.</summary>
internal sealed class GeminiKeyIntents(
    IReadOnlyDictionary<EngineName, ICloudKeyControls> controls, DirectionsPart directions, SettingsIntents saves)
{
    private readonly ICloudKeyControls keys = controls[EngineName.Gemini];
    private Task<IntentAnswer>? pending;

    public CloudKeyStatus Status => keys.KeyStatus;
    public bool IsBusy => pending is not null;

    public static bool Handles(string name) => name is "enter-gemini-key" or "remove-gemini-key" or "check-gemini-key";

    // How a rejected key is replaced, said wherever Google rejects one (G3).
    private static readonly string KeyHelp = EngineRegistry.Describe(EngineName.Gemini).Provider!.RejectedKeyHelp;

    // The window owns the pending slot until it delivers the result, including across page recovery.
    public Task<IntentAnswer> Start(Intent intent)
    {
        var engineChoiceVersion = saves.EngineChoiceVersion;
        pending = Task.Run(() => Change(intent, engineChoiceVersion));
        return pending;
    }

    public void Complete() => pending = null;

    public void WaitForCompletion() => Volatile.Read(ref pending)?.GetAwaiter().GetResult();

    private async Task<IntentAnswer> Change(Intent intent, long engineChoiceVersion)
    {
        try
        {
            var result = intent.Name switch
            {
                "enter-gemini-key" => await Enter(intent.Arguments, engineChoiceVersion).ConfigureAwait(false),
                "check-gemini-key" => await Recheck(intent.Arguments).ConfigureAwait(false),
                _ => await Remove(intent.Arguments).ConfigureAwait(false),
            };

            // A replacement must not make the engine ready again before Directions handles a removal.
            await directions.Drained().ConfigureAwait(false);
            return result;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return IntentAnswer.No("The Gemini key change could not be completed.");
        }
    }

    private async Task<IntentAnswer> Enter(IReadOnlyDictionary<string, string> arguments, long engineChoiceVersion)
    {
        if (arguments.Count != 1 || !arguments.TryGetValue("key", out var candidate))
        {
            return IntentAnswer.No("Enter a Gemini API key.");
        }

        var result = await keys.EnterKeyAsync(candidate).ConfigureAwait(false);
        IntentAnswer answer = (result.Check, result.Change) switch
        {
            (CloudKeyCheckResult.Accepted, CloudKeyChange.Saved) => new(true, "Gemini accepted the API key. The key was saved."),
            (CloudKeyCheckResult.Accepted, CloudKeyChange.SaveFailed) => IntentAnswer.No("Gemini accepted the API key, but the key could not be saved."),
            (CloudKeyCheckResult.Unchecked, CloudKeyChange.Saved) => new(true, "The API key was saved as unchecked. Gemini could not confirm it."),
            (CloudKeyCheckResult.Unchecked, CloudKeyChange.SaveFailed) => IntentAnswer.No("Gemini could not check the API key, and the key could not be saved."),
            (CloudKeyCheckResult.Rejected, CloudKeyChange.Removed) => IntentAnswer.No("Gemini rejected the saved API key. The key was removed."),
            (CloudKeyCheckResult.Rejected, CloudKeyChange.RemovalFailed) => IntentAnswer.No("Gemini rejected the saved API key, but the key could not be removed."),
            (CloudKeyCheckResult.Rejected, _) => IntentAnswer.No($"Google rejected this key, so it was not saved. {KeyHelp}"),
            _ => IntentAnswer.No("Enter a Gemini API key without spaces."),
        };

        if (result.Change == CloudKeyChange.Saved)
        {
            var selection = await saves.SelectGeminiForSavedKey(engineChoiceVersion).ConfigureAwait(false);
            if (!selection.Accepted)
            {
                return IntentAnswer.No($"{answer.Reason} {selection.Reason}");
            }

            // Said only when the save did select Gemini; a Local engine that stays selected is not claimed changed.
            if (selection.Reason is { Length: > 0 })
            {
                return answer with { Reason = $"{answer.Reason} {selection.Reason}" };
            }
        }

        return answer;
    }

    private async Task<IntentAnswer> Recheck(IReadOnlyDictionary<string, string> arguments)
    {
        if (arguments.Count != 0)
        {
            return IntentAnswer.No("Checking the Gemini API key again takes no arguments.");
        }

        // The stored key is checked where it is kept; the page never sends it back, and a rejection never removes it (G3).
        var result = await keys.RecheckKeyAsync().ConfigureAwait(false);
        return result switch
        {
            null => IntentAnswer.No("No unchecked Gemini API key is stored."),
            { Check: CloudKeyCheckResult.Accepted, Change: CloudKeyChange.Saved } => new(true, "Google accepted the API key. It is now checked."),
            { Check: CloudKeyCheckResult.Accepted } => IntentAnswer.No("Google accepted the API key, but its checked mark could not be saved. The key stays stored as unchecked."),
            { Check: CloudKeyCheckResult.Rejected } => IntentAnswer.No($"Google rejected the stored key. It stays stored as unchecked until you replace or remove it. {KeyHelp}"),
            _ => IntentAnswer.No("Google could not confirm the key. It stays stored as unchecked."),
        };
    }

    private async Task<IntentAnswer> Remove(IReadOnlyDictionary<string, string> arguments)
    {
        if (arguments.Count != 0)
        {
            return IntentAnswer.No("Removing the Gemini API key takes no arguments.");
        }

        return await keys.RemoveKeyAsync().ConfigureAwait(false)
            ? new(true, "The Gemini API key was removed.")
            : IntentAnswer.No("The Gemini API key could not be removed.");
    }
}
