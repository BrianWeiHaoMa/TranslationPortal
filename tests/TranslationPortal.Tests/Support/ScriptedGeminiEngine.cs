using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>Controls Gemini's key operations at the same engine boundary as its speech steps.</summary>
internal sealed class ScriptedGeminiEngine : ScriptedEngine, ICloudKeyControls
{
    private readonly object gate = new();
    private GeminiKeyStatus status;

    /// <summary>Offers what the real Gemini catalogue offers until a check calls <see cref="ScriptedEngine.SetLanguages"/>.</summary>
    public ScriptedGeminiEngine()
        : base(EngineName.Gemini) => SetLanguages([.. GeminiCatalogue.Languages]);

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

    public Task<bool> RetryReadAsync() => Task.FromResult(false);

    public async Task<GeminiKeyEntryResult> EnterKeyAsync(string candidate, bool replaceUnreadable)
    {
        Assert.False(replaceUnreadable);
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

    /// <summary>The provider's verdict on a stored key checked again; a rejection or no reply keeps it, as the owner does.</summary>
    public GeminiKeyCheckResult RecheckVerdict { get; set; } = GeminiKeyCheckResult.Accepted;

    public bool RecheckSaveSucceeds { get; set; } = true;

    public Task<GeminiKeyEntryResult?> RecheckKeyAsync()
    {
        var stored = KeyStatus;
        if (!stored.IsStored || stored.IsChecked)
        {
            return Task.FromResult<GeminiKeyEntryResult?>(null);
        }

        if (RecheckVerdict != GeminiKeyCheckResult.Accepted)
        {
            return Task.FromResult<GeminiKeyEntryResult?>(new(RecheckVerdict, GeminiKeyChange.Unchanged));
        }

        if (!RecheckSaveSucceeds)
        {
            return Task.FromResult<GeminiKeyEntryResult?>(new(RecheckVerdict, GeminiKeyChange.SaveFailed));
        }

        Publish(stored with { IsChecked = true });
        return Task.FromResult<GeminiKeyEntryResult?>(new(RecheckVerdict, GeminiKeyChange.Saved));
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
