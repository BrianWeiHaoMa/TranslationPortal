using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>Runs one Gemini credential change at a time, away from the window and Directions threads.</summary>
internal sealed class GeminiKeyIntents(IGeminiKeyControls keys, DirectionsPart directions, SettingsIntents saves)
{
    private Task<IntentAnswer>? pending;

    public GeminiKeyStatus Status => keys.KeyStatus;
    public bool IsBusy => pending is not null;

    public static bool Handles(string name) => name is "enter-gemini-key" or "remove-gemini-key";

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
            var result = intent.Name == "enter-gemini-key"
                ? await Enter(intent.Arguments, engineChoiceVersion).ConfigureAwait(false)
                : await Remove(intent.Arguments).ConfigureAwait(false);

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
            (GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved) => new(true, "Gemini accepted the API key. The key was saved."),
            (GeminiKeyCheckResult.Accepted, GeminiKeyChange.SaveFailed) => IntentAnswer.No("Gemini accepted the API key, but the key could not be saved."),
            (GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved) => new(true, "The API key was saved as unchecked. Gemini could not confirm it."),
            (GeminiKeyCheckResult.Unchecked, GeminiKeyChange.SaveFailed) => IntentAnswer.No("Gemini could not check the API key, and the key could not be saved."),
            (GeminiKeyCheckResult.Rejected, GeminiKeyChange.Removed) => IntentAnswer.No("Gemini rejected the saved API key. The key was removed."),
            (GeminiKeyCheckResult.Rejected, GeminiKeyChange.RemovalFailed) => IntentAnswer.No("Gemini rejected the saved API key, but the key could not be removed."),
            (GeminiKeyCheckResult.Rejected, _) => IntentAnswer.No("Gemini rejected the API key. The stored key status is unchanged."),
            _ => IntentAnswer.No("Enter a Gemini API key without spaces."),
        };

        if (result.Change == GeminiKeyChange.Saved)
        {
            var selection = await saves.SelectGeminiForSavedKey(engineChoiceVersion).ConfigureAwait(false);
            if (!selection.Accepted)
            {
                return IntentAnswer.No($"{answer.Reason} {selection.Reason}");
            }
        }

        return answer;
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
