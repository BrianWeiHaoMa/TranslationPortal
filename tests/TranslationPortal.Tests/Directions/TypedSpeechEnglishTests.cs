using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

[Collection(RealLocalEngine.Collection)]
public sealed class TypedSpeechEnglishTests
{
    [Theory]
    [InlineData(false, "Price 5₹")]
    [InlineData(true, "Take 5±2")]
    public async Task An_unreadable_sign_fails_the_whole_line_and_the_next_is_voiced(bool translated, string unreadable)
    {
        using var local = new RealLocalEngine(testVoice: true);
        Assert.True(local.Engine.SetProcessing(LocalProcessing.ProcessorOnly));
        Assert.Null(await local.Engine.Prepare(default).WaitAsync(EventWait.Limit));
        var translation = new EnglishReplies(local.Engine, unreadable)
        {
            NamedVoices = new Dictionary<Language, IReadOnlyList<string>> { [Language.English] = ["af_heart"] },
        };
        translation.SetReady(true);
        using var rig = new DirectionsRig(localEngine: translated ? translation : local.Engine) { AcknowledgeEachEntry = true };
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null);
        if (!translated)
        {
            rig.SelectNewProfile(Language.English, Language.English);
        }

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var submitted = translated ? "最初" : unreadable;
        Say(rig, submitted, 1, UtteranceOutcome.Failed);
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(submitted, rig.Entry(1).RecognizedText);
        Assert.Equal(translated ? unreadable : null, rig.Entry(1).TranslatedText);
        Assert.Equal(new StepFailure(FailureCause.EngineError, "The local engine could not voice the translation."), rig.Entry(1).Failure);
        HeardCues.AssertCue(ProductSound.Failure, Signals.Channel(headphones.HandedToEveryStream, 2, 0), tolerance: 1e-4f);
        Assert.Empty(rig.ClipFrames());

        Say(rig, translated ? "次" : "We need ≥5", 2, UtteranceOutcome.Voiced);
        Assert.NotEmpty(rig.ClipFrames());
    }

    [Fact]
    public async Task A_line_ending_in_a_drawn_out_word_is_voiced_as_it_was_typed()
    {
        using var local = new RealLocalEngine(testVoice: true);
        Assert.True(local.Engine.SetProcessing(LocalProcessing.ProcessorOnly));
        Assert.Null(await local.Engine.Prepare(default).WaitAsync(EventWait.Limit));
        using var rig = new DirectionsRig(localEngine: local.Engine) { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        rig.SelectNewProfile(Language.English, Language.English);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        Say(rig, "Let's go~", 1, UtteranceOutcome.Voiced);

        Assert.Equal("Let's go~", rig.Entry(1).RecognizedText);
        Assert.NotEmpty(rig.ClipFrames());
    }

    private static void Say(DirectionsRig rig, string text, int number, UtteranceOutcome expected)
    {
        Assert.True(rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = text })).Accepted);
        Assert.True(SpinWait.SpinUntil(() =>
        {
            rig.Advance(TimeSpan.FromMilliseconds(20));
            return rig.Entry(number).Outcome is not null;
        }, EventWait.Limit));
        Assert.Equal(expected, rig.Entry(number).Outcome);
    }

    // Supply a translation even when local translation preflight would refuse it, to exercise synthesis independently.
    private sealed class EnglishReplies(LocalEngine host, string unreadable) : ScriptedEngine(EngineName.Local), IEngine
    {
        Task<StepResult<string>> IEngine.Translate(
            string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon) =>
            Task.FromResult(StepResult<string>.Done(text == "最初" ? unreadable : "We need ≥5"));

        Task<StepResult<SynthesizedClip>> IEngine.Synthesize(
            string text, Language language, string voice, CancellationToken abandon, string style, VoiceSpeed speed) =>
            host.Synthesize(text, language, voice, abandon, style, speed);
    }
}
