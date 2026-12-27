namespace TranslationPortal.Engines;

/// <summary>The Gemini engine uses the key owner for every provider request.</summary>
public sealed class GeminiEngine(CloudKeys keys) : IEngine, ICloudKeyControls
{
    // Speech goes wherever the owner sends, so only Gemini's own owner may serve it (G3).
    private readonly GeminiSpeech speech = new(keys.IsFor(GeminiProvider.Keys)
        ? keys.SendAsync
        : throw new ArgumentException("Gemini's engine needs Gemini's key owner.", nameof(keys)));

    public EngineName Name => EngineName.Gemini;

    public bool IsReady => keys.Status.IsStored;

    CloudKeyStatus ICloudKeyControls.KeyStatus => keys.Status;

    Task<CloudKeyEntryResult> ICloudKeyControls.EnterKeyAsync(string candidate, bool replaceUnreadable) =>
        keys.EnterAsync(candidate, replaceUnreadable);

    Task<bool> ICloudKeyControls.RetryReadAsync() => keys.RetryReadAsync();

    Task<bool> ICloudKeyControls.RemoveKeyAsync() => keys.RemoveAsync();

    Task<CloudKeyEntryResult?> ICloudKeyControls.RecheckKeyAsync() => keys.RecheckAsync();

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

    public Task<StepResult<SynthesizedClip>> Synthesize(
        string text, Language language, string voice, CancellationToken abandon, string style = "", VoiceSpeed speed = VoiceSpeed.Normal) =>
        speech.Synthesize(text, language, voice, abandon, style, speed);
}
