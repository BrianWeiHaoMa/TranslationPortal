using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>Controls Gemini's key operations at the same engine boundary as its speech steps.</summary>
internal sealed class ScriptedGeminiEngine() : ScriptedEngine(EngineName.Gemini), IGeminiKeyControls
{
    private readonly object gate = new();
    private GeminiKeyStatus status;

    public GeminiKeyStatus KeyStatus
    {
        get
        {
            lock (gate)
            {
                return status;
            }
        }
    }

    public Func<string, Task<GeminiKeyEntryResult>> Check { get; set; } =
        _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved));

    public bool RemovalSucceeds { get; set; } = true;

    public async Task<GeminiKeyEntryResult> EnterKeyAsync(string candidate)
    {
        var result = await Check(candidate);
        if (result.Change == GeminiKeyChange.Saved)
        {
            Publish(GeminiKeyStatus.Saved(candidate, result.Check == GeminiKeyCheckResult.Accepted));
        }
        else if (result.Change == GeminiKeyChange.Removed)
        {
            Publish(default);
        }

        return result;
    }

    public Task<bool> RemoveKeyAsync()
    {
        if (RemovalSucceeds)
        {
            Publish(default);
        }

        return Task.FromResult(RemovalSucceeds);
    }

    private void Publish(GeminiKeyStatus next)
    {
        lock (gate)
        {
            status = next;
        }

        SetReady(next.IsStored);
    }
}
