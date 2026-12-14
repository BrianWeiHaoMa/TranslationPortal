using System.Collections.Immutable;
using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// One language's voices under the engine the window shows: the one in use, the engine's default (G7, Composition
/// Engines), and the latest test voiced whole in that language under that engine, which its samples say, if any.
/// </summary>
internal sealed record LanguageVoices(Language Language, ImmutableArray<string> Voices, string InUse, string Default, string? TestText = null)
{
    public bool Equals(LanguageVoices? other) =>
        other is not null && Language == other.Language && InUse == other.InUse && Default == other.Default
        && TestText == other.TestText && Voices.SequenceEqual(other.Voices);

    public override int GetHashCode() => HashCode.Combine(Language, InUse, Default, TestText, Voices.Length);
}

/// <summary>A test (G29) voiced whole: the engine stamped on it, the language it was voiced in, and the very text voiced.</summary>
internal sealed record VoicedTest(EngineName Engine, Language Language, string Text);

/// <summary>
/// A sample of a voice of <see cref="Engine"/> being synthesized (<see cref="Playing"/> false) or played on the headphones.
/// It can outlive a change of the engine whose voices the view lists, so the engine tells its own voice from a namesake.
/// </summary>
internal sealed record VoiceSampleView(EngineName Engine, Language Language, string Voice, bool Playing);

/// <summary>
/// A sample of a voice of <see cref="Engine"/> that could not play: refused or ended for what it <see cref="Lacked"/>, or
/// failed with the engine's <see cref="Failure"/> sentence.
/// </summary>
internal sealed record VoiceSampleSetback(
    EngineName Engine, Language Language, string Voice, OutgoingLacks Lacked, string? Failure, HeadphoneOutput? LostOutput = null);

/// <summary>
/// The Voices view: for the effective engine, each language it offers with its voices; the sample in progress; and the
/// latest sample of its voices that could not play, until the next sample is asked for.
/// </summary>
internal sealed record VoicesView(EngineName Engine, ImmutableArray<LanguageVoices> Languages, VoiceSampleView? Sample, VoiceSampleSetback? Setback)
{
    public OutgoingLacks SampleLacks { get; init; }
    public bool SetbackOutputChanged { get; init; }
    public long SetbackOccurrence { get; init; }

    public bool Equals(VoicesView? other) =>
        other is not null && Engine == other.Engine && Sample == other.Sample && Setback == other.Setback
        && SampleLacks == other.SampleLacks && SetbackOutputChanged == other.SetbackOutputChanged && SetbackOccurrence == other.SetbackOccurrence
        && Languages.SequenceEqual(other.Languages);

    public override int GetHashCode() => HashCode.Combine(Engine, Sample, Setback, SampleLacks, SetbackOutputChanged, SetbackOccurrence, Languages.Length);
}

/// <summary>
/// Voice samples (G29: "Wherever the user chooses a voice, they can hear a sample of it in the headphones"). A sample is
/// a <c>synthesize</c>, in the voice's language, of the latest test voiced whole in that language under the same engine
/// in this run, or of a fixed sentence before there is one, played on the headphones only, never on the virtual
/// microphone and never with a monitor copy (the G6 entry). It is not an utterance: it has no transcript entry, no
/// recent-conversation turn and no lag limit. Its synthesis runs off Directions' thread (R1), and the engine it asks
/// is kept from release until that step ends, as an utterance stamped with it keeps it (the stamp entry). A new sample
/// supersedes the one before: one still being synthesized is never played, one playing is stopped by its identifier.
/// </summary>
public sealed partial class DirectionsPart
{
    private readonly List<VoiceSample> samplesInSynthesis = [];
    private readonly CancellationTokenSource samplesShutdown = new();
    private VoiceSample? sample;
    private VoiceSampleSetback? sampleSetback;

    // In memory for this run only (N3, R4): per language, the latest test voiced whole under each engine, with the order
    // it was voiced in. Keyed by the engine stamped on the test, never the one selected later (see SampleText).
    private readonly Dictionary<(EngineName Engine, Language Language), (string Text, long Order)> voicedTests = [];
    private long voicedTestsCount;

    /// <summary>What a sample of a voice says in that voice's language: every word plain to its engine's voice (Composition Engines, T5).</summary>
    public static string SampleSentence(Language language) => language switch
    {
        Language.English => "Hello, this is how I sound when I speak for you.",
        Language.Japanese => "こんにちは、この声で話します。",
        Language.MandarinChinese => "你好，我会用这个声音说话。",
        Language.Korean => "안녕하세요, 이 목소리로 당신 대신 말할게요.",
        Language.Spanish => "Hola, así sueno cuando hablo por ti.",
        Language.BrazilianPortuguese => "Olá, é assim que eu soo quando falo por você.",
        Language.French => "Bonjour, voici ma voix quand je parle pour vous.",
        Language.German => "Hallo, so klinge ich, wenn ich für dich spreche.",
        Language.Russian => "Здравствуйте, так звучит мой голос, когда я говорю за вас.",
        Language.Italian => "Ciao, ecco come suono quando parlo per te.",
        Language.Polish => "Cześć, tak brzmię, kiedy mówię za ciebie.",
        Language.Turkish => "Merhaba, senin yerine konuşurken sesim böyle.",
        Language.Vietnamese => "Xin chào, đây là giọng của tôi khi tôi nói thay bạn.",
        Language.Indonesian => "Halo, beginilah suara saya saat berbicara untuk Anda.",
        Language.Dutch => "Hallo, zo klink ik als ik voor je spreek.",
        Language.Hindi => "नमस्ते, आपकी ओर से बोलते समय मेरी आवाज़ ऐसी सुनाई देती है।",
        // Written Cantonese in traditional characters, as the voice reads it.
        Language.Cantonese => "你好，我會用呢把聲同你講嘢。",
        Language.Filipino => "Kumusta, ganito ang boses ko kapag nagsasalita ako para sa iyo.",
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Not a known value."),
    };

    /// <summary>
    /// What a sample of <paramref name="engine"/>'s voice in <paramref name="language"/> says now: the latest test voiced
    /// whole in that language that the engine may be given, or the fixed sentence. The local engine, which sends nothing
    /// off the PC, may be given any; a cloud engine only a test it voiced itself, since the text of an utterance begun
    /// under the local engine never leaves the PC (G2).
    /// </summary>
    private string SampleText(EngineName engine, Language language) => TestTextFor(engine, language) ?? SampleSentence(language);

    private string? TestTextFor(EngineName engine, Language language) =>
        voicedTests.Where(test => test.Key.Language == language && (engine.IsLocal() || test.Key.Engine == engine))
            .OrderByDescending(test => test.Value.Order).Select(test => test.Value.Text).FirstOrDefault();

    private void RememberVoicedTest(VoicedTest voiced) => voicedTests[(voiced.Engine, voiced.Language)] = (voiced.Text, ++voicedTestsCount);

    private IEnumerable<EngineName> SampledEngines() => samplesInSynthesis.Select(asked => asked.Engine.Name);

    private VoicesView VoicesState()
    {
        var languages = ImmutableArray<LanguageVoices>.Empty;
        var engine = engines.GetValueOrDefault(effectiveEngine);
        if (engine is not null)
        {
            var offered = engine.Languages;
            languages = [.. Enum.GetValues<Language>().Where(offered.Contains).Select(language => new LanguageVoices(
                language, [.. engine.Voices(language)], UtteranceStamp.VoiceInUse(document!, engine, language), engine.DefaultVoice(language),
                TestTextFor(effectiveEngine, language)))];
        }

        // A setback belongs to the engine whose voice was sampled. Only its own voice list can show it.
        var shownSetback = sampleSetback?.Engine == effectiveEngine ? sampleSetback : null;
        return new VoicesView(
            effectiveEngine,
            languages,
            sample is { } current ? new VoiceSampleView(current.Engine.Name, current.Language, current.Voice, current.ClipId is not null) : null,
            shownSetback)
        {
            SampleLacks = sampleSetback is { } last ? VoiceSampleLacks(engines.GetValueOrDefault(last.Engine), last.LostOutput) : OutgoingLacks.None,
            SetbackOutputChanged = headphones.WorkingOutputChanged(shownSetback?.LostOutput),
        };
    }

    private OutgoingLacks VoiceSampleLacks(IEngine? engine, HeadphoneOutput? lostOutput = null) =>
        (engine is { IsReady: true } ? OutgoingLacks.None : OutgoingLacks.EngineNotReady)
        | (headphones.IsPresent && !headphones.LostOutputStillReported(lostOutput) ? OutgoingLacks.None : OutgoingLacks.Headphones);

    private IntentAnswer SampleVoice(Intent intent)
    {
        if (intent.Arguments.Count != 3
            || !EngineNames.TryParse(intent.Arguments.GetValueOrDefault("engine"), out var engineName)
            || !LanguageNames.TryParse(intent.Arguments.GetValueOrDefault("language"), out var language)
            || intent.Arguments.GetValueOrDefault("voice") is not { } voice)
        {
            return IntentAnswer.No("Choose a voice from the Voices view to hear a sample of it.");
        }

        // The page lists the effective engine's voices; a list it showed before another engine took effect is stale.
        if (engineName != effectiveEngine || engines.GetValueOrDefault(effectiveEngine) is not { } engine)
        {
            return IntentAnswer.No($"{EngineWords(effectiveEngine)} is now the selected engine. Choose one of its voices to hear a sample.");
        }

        if (!engine.Languages.Contains(language) || !engine.Voices(language).Contains(voice))
        {
            return IntentAnswer.No($"{EngineWords(engineName)} offers no voice named \"{voice}\" for that language.");
        }

        var lacks = VoiceSampleLacks(engine);
        if (lacks != OutgoingLacks.None)
        {
            sampleSetback = new VoiceSampleSetback(engineName, language, voice, lacks, null);
            Publish();
            return IntentAnswer.WithSetback(OutgoingNeeds.Describe("A voice sample", lacks));
        }

        SupersedeSample();
        StopReplay();
        sampleSetback = null;
        var asked = new VoiceSample(engine, language, voice);
        sample = asked;
        samplesInSynthesis.Add(asked);
        Task<StepResult<SynthesizedClip>> synthesis;
        try
        {
            // A superseded sample's step is left to end, never abandoned: the local engine ends its host when an
            // abandoned step does not answer at once, and the next utterance would then wait for the models to load.
            // A sample is the voice itself: no style and the normal speed, whatever either direction's speed (Composition Engines).
            synthesis = engine.Synthesize(SampleText(engineName, language), language, voice, samplesShutdown.Token);
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            synthesis = Task.FromException<StepResult<SynthesizedClip>>(thrown);
        }

        synthesis.ContinueWith(
            ended => thread.Post(() => SampleSynthesized(asked, ended)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        Publish();
        return IntentAnswer.Yes;
    }

    private void SupersedeSample()
    {
        if (sample?.ClipId is { } playing)
        {
            router!.StopOnHeadphones(playing);
        }

        sample = null;
    }

    private void SampleSynthesized(VoiceSample asked, Task<StepResult<SynthesizedClip>> ended)
    {
        samplesInSynthesis.Remove(asked);
        if (asked != sample)
        {
            return;
        }

        var result = ended.IsCompletedSuccessfully ? ended.Result : null;
        var failure = result is null ? StepFailure.EngineStopped : result.Failure;
        if (failure is null && result!.Value is not { Samples.Length: > 0, SampleRate: > 0 })
        {
            failure = StepFailure.EngineStopped;
        }

        if (failure is not null || !headphones.IsPresent)
        {
            sample = null;
            sampleSetback = new VoiceSampleSetback(
                asked.Engine.Name, asked.Language, asked.Voice, failure is null ? OutgoingLacks.Headphones : OutgoingLacks.None, failure?.Sentence);
            Publish();
            return;
        }

        var clip = result!.Value!;
        var owner = new SampleClipOwner(this, asked);
        asked.ClipId = clips.Take(owner);
        asked.PlayingOn = headphones.Output;
        Publish();
        router!.PlayOnHeadphones(new Clip(asked.ClipId.Value, clip.Samples, clip.SampleRate, document!.OutgoingVoiceVolume));
    }

    private void SampleEnded(VoiceSample ended, ClipEnd end)
    {
        if (ended != sample)
        {
            return;
        }

        sample = null;
        if (end == ClipEnd.LostWithEndpoint)
        {
            sampleSetback = new VoiceSampleSetback(ended.Engine.Name, ended.Language, ended.Voice, OutgoingLacks.Headphones,
                null, LostOutput: ended.PlayingOn);
        }

        Publish();
    }

    private static string EngineWords(EngineName engine) => EngineRegistry.Describe(engine).SentenceSubject;

    private sealed class VoiceSample(IEngine engine, Language language, string voice)
    {
        public IEngine Engine { get; } = engine;

        public Language Language { get; } = language;

        public string Voice { get; } = voice;

        /// <summary>Its clip's identifier once handed to the headphones.</summary>
        public long? ClipId { get; set; }
        public HeadphoneOutput PlayingOn { get; set; }
    }

    private sealed class SampleClipOwner(DirectionsPart part, VoiceSample owned) : IClipOwner
    {
        public void ClipStarted(long clipId, Instant at)
        {
        }

        public void ClipEnded(long clipId, ClipEnd end) => part.SampleEnded(owned, end);
    }
}
