namespace TranslationPortal.Engines;

/// <summary>
/// The one boundary both engines serve (Composition Engines); Directions calls nothing else of an engine. Each step
/// ends in its result or in a failure carrying one cause. Directions can abandon any step through its token, and an
/// abandoned step's result is discarded. An engine never shortens or drops the context or conversation it is given: a
/// request that does not fit fails.
/// </summary>
public interface IEngine
{
    /// <summary>Its stored name (<see cref="EngineNames"/>).</summary>
    EngineName Name { get; }

    /// <summary>Ready to serve: the local models downloaded, or a cloud key stored. Decides G21 alone, never <see cref="Prepare"/>.</summary>
    bool IsReady { get; }

    /// <summary>Raised, on any thread, after <see cref="IsReady"/> or <see cref="Languages"/> changed.</summary>
    event Action? ReadinessChanged;

    /// <summary>The languages it offers, each as the user's language and as the call's.</summary>
    IReadOnlySet<Language> Languages { get; }

    /// <summary>Its voices for <paramref name="language"/>, each by the name the engine gives it.</summary>
    IReadOnlyList<string> Voices(Language language);

    /// <summary>The voice used for <paramref name="language"/> until the user chooses one.</summary>
    string DefaultVoice(Language language);

    /// <summary>
    /// The text spoken in <paramref name="samples"/>, mono 16 kHz, in <paramref name="language"/>, which it is told and
    /// never guesses. Sound in which it finds no words fails with <see cref="FailureCause.NoSpeech"/>.
    /// </summary>
    Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon);

    /// <summary>
    /// <paramref name="text"/> in <paramref name="to"/>, given the profile's context and the recent conversation in order.
    /// Returns only text its own <see cref="Synthesize"/> speaks as plain words.
    /// </summary>
    Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon);

    /// <summary>
    /// <paramref name="text"/> spoken in <paramref name="voice"/>, as one whole clip. <paramref name="style"/> is how the
    /// voice should deliver it, which an engine may ignore; it never changes the words spoken (G18). Blank is no style.
    /// <paramref name="speed"/> is how fast it is spoken: a voice model that takes no numeric speed is given a non-normal
    /// one as part of the delivery style (Composition Engines).
    /// </summary>
    Task<StepResult<SynthesizedClip>> Synthesize(
        string text, Language language, string voice, CancellationToken abandon, string style = "", VoiceSpeed speed = VoiceSpeed.Normal);

    /// <summary>Ends when the engine can serve (null), or in a failure.</summary>
    Task<StepFailure?> Prepare(CancellationToken abandon);
}
