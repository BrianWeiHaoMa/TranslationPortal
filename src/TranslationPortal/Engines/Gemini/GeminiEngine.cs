namespace TranslationPortal.Engines;

/// <summary>The Gemini engine uses the credential owner for every provider request.</summary>
public sealed class GeminiEngine(GeminiKeys keys) : IEngine, IGeminiKeyControls
{
    private readonly GeminiSpeech speech = new(keys.SendAsync);

    public EngineName Name => EngineName.Gemini;

    public bool IsReady => keys.Status.IsStored;

    GeminiKeyStatus IGeminiKeyControls.KeyStatus => keys.Status;

    Task<GeminiKeyEntryResult> IGeminiKeyControls.EnterKeyAsync(string candidate) => keys.EnterAsync(candidate);

    Task<bool> IGeminiKeyControls.RemoveKeyAsync() => keys.RemoveAsync();

    Task<GeminiKeyEntryResult?> IGeminiKeyControls.RecheckKeyAsync() => keys.RecheckAsync();

    public event Action? ReadinessChanged
    {
        add => keys.PresenceChanged += value;
        remove => keys.PresenceChanged -= value;
    }

    public IReadOnlySet<Language> Languages => GeminiCatalogue.Languages;

    public IReadOnlyList<string> Voices(Language language) =>
        Languages.Contains(language) ? GeminiCatalogue.Voices : [];

    public string DefaultVoice(Language language) =>
        Languages.Contains(language) ? "Kore" : throw new ArgumentOutOfRangeException(nameof(language));

    public Task<StepFailure?> Prepare(CancellationToken abandon) => abandon.IsCancellationRequested
        ? Task.FromCanceled<StepFailure?>(abandon)
        : Task.FromResult(IsReady ? null : GeminiSpeech.MissingKey);

    public Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon) =>
        speech.Recognize(samples, language, abandon);

    public Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon) =>
        speech.Translate(text, from, to, context, conversation, abandon);

    public Task<StepResult<SynthesizedClip>> Synthesize(string text, Language language, string voice, CancellationToken abandon) =>
        speech.Synthesize(text, language, voice, abandon);
}
