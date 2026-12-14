using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class TypedSpeechTests
{
    private const string Text = "Look right";
    private const string Translation = "To your right";
    private const float SpokenLevel = 0.25f;
    private const float TypedLevel = -0.375f;
    private const int LagLimit = SettingsRules.MinOutgoingLagLimitMilliseconds;

    [Theory]
    [InlineData(OutgoingMode.Off)]
    [InlineData(OutgoingMode.PassThrough)]
    public void RefusesOutsideTranslationAndTest(OutgoingMode mode)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        if (mode == OutgoingMode.PassThrough)
        {
            Assert.True(rig.Switch(mode).Accepted);
        }

        Assert.Equal(mode, rig.View.Mode);
        AssertRefusedWithoutEntry(rig, () => Say(rig, Text), canSayText: false);
    }

    [Fact]
    public async Task RefusesWhileHeadphoneTestPrepares()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresentUnderLagLimit(null);
        using var preparation = rig.Local.HoldPreparation();
        StartTest(rig);
        await preparation.Entered.WaitAsync(EventWait.Limit);

        AssertRefusedWithoutEntry(rig, () => Say(rig, Text), canSayText: false);

        preparation.Finish();
        rig.WaitForView(view => view.HeadphoneTest.AwaitingHold);
        Assert.True(rig.View.CanSayText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("! + \U0001F642")]
    [InlineData("\tLook right")]
    [InlineData("Look right\n")]
    [InlineData("Look\rright")]
    [InlineData("Look\u0000right")]
    [InlineData("Look\u0085right")]
    [InlineData("Look\u2028right")]
    [InlineData("Look\u2029right")]
    public void RefusesInvalidLines(string text)
    {
        using var rig = new DirectionsRig();
        StartTranslating(rig);
        AssertRefusedWithoutEntry(rig, () => Say(rig, text), canSayText: true);
    }

    [Theory]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void RefusesUnpairedSurrogates(int codeUnit)
    {
        using var rig = new DirectionsRig();
        StartTranslating(rig);
        AssertRefusedWithoutEntry(rig, () => Say(rig, $"Look{(char)codeUnit}right"), canSayText: true);
    }

    [Fact]
    public void RefusesOverTwoThousandUtf16Units()
    {
        using var rig = new DirectionsRig();
        StartTranslating(rig);
        var text = new string('a', 1999) + "\U00010400";
        AssertRefusedWithoutEntry(rig, () => Say(rig, $" {text} "), canSayText: true);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("wrong", false)]
    [InlineData(Intent.SayTextText, true)]
    public void RefusesArgumentsOtherThanOneText(string? key, bool extra)
    {
        using var rig = new DirectionsRig();
        StartTranslating(rig);
        var arguments = new Dictionary<string, string>();
        if (key is not null)
        {
            arguments.Add(key, Text);
        }

        if (extra)
        {
            arguments.Add("extra", Text);
        }

        AssertRefusedWithoutEntry(rig, () => rig.Ask(new Intent(Intent.SayTextName, arguments)), canSayText: true);
    }

    [Theory]
    [InlineData("I can hear you")]
    [InlineData("\U00010400")]
    [InlineData("\U0001D7CE")]
    public void TrimsAndVoicesWithoutRecognition(string text)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        rig.Settle();

        Assert.True(rig.View.CanSayText);
        Assert.True(Say(rig, $"  {text}  ").Accepted);
        var translation = rig.EndTranslate(Translation);
        Assert.Equal((text, Language.Japanese, Language.English, rig.Settings.Current.SelectedProfile!.Context),
            (translation.Text, translation.From, translation.To, translation.Context));
        Assert.Equal(new SynthesizeGiven(Translation, Language.English, "en-voice-2"), rig.EndSynthesize(Clip(TypedLevel)));
        rig.Advance(Ms(500));

        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Equal((Direction.Outgoing, text, Translation, UtteranceOutcome.Voiced, false),
            (rig.Entry(1).Direction, rig.Entry(1).RecognizedText, rig.Entry(1).TranslatedText, rig.Entry(1).Outcome, rig.Entry(1).IsTest));
        Assert.Equal(Enumerable.Repeat(TypedLevel * 0.5f, 4800), rig.ClipFrames());
    }

    [Fact]
    public void AcceptsTwoThousandUtf16UnitsAfterTrimming()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var text = new string('a', 1998) + "\U00010400";

        Assert.True(Say(rig, $" {text} ").Accepted);
        Assert.Equal(text, FinishTyped(rig, Translation).Text);
        rig.Advance(Ms(500));

        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Equal(text, rig.Entry(1).RecognizedText);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void WaitsBehindAnOlderPushToTalkHold()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        microphone.Sound = _ => 0.125f;
        StartMode(rig);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        Assert.True(Say(rig, Text).Accepted);
        rig.Advance(Ms(300));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.ClipFrames());

        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        AssertSpokenThenTyped(rig);
    }

    [Fact]
    public void WaitsBehindAnOlderOpenMicCapture()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(201).IsSaved);
        rig.Settle();
        StartMode(rig);
        microphone.Feed(SpeechSamples.Vowels(12_288));
        rig.Advance(Ms(400));
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        Assert.True(Say(rig, Text).Accepted);
        rig.Advance(Ms(100));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.ClipFrames());

        rig.Advance(Ms(1000));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        AssertSpokenThenTyped(rig);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void WaitsBehindEachOlderEngineStep(int phase)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        rig.Hold();
        if (phase >= 1)
        {
            rig.EndRecognize("Older speech");
        }

        if (phase >= 2)
        {
            rig.EndTranslate("Older translation");
        }

        Assert.True(Say(rig, Text).Accepted);
        rig.Advance(Ms(300));
        Assert.Equal(phase + 1, rig.Local.Steps.Count);
        Assert.Single(rig.Local.Steps, step => step.IsOpen);
        Assert.Empty(rig.ClipFrames());

        AssertSpokenThenTyped(rig, phase);
    }

    [Fact]
    public async Task FailedPreparationMarksFirstTypedEntryAndNextRecovers()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        var failure = new StepFailure(FailureCause.ProviderUnreachable, "Preparation could not reach the provider.");
        using var first = rig.Local.HoldPreparation();
        StartMode(rig);
        await first.Entered.WaitAsync(EventWait.Limit);
        first.Finish(failure);
        rig.WaitForView(view => view.Mode == OutgoingMode.Translating);

        Assert.True(Say(rig, Text).Accepted);
        rig.Advance(Ms(1000));
        Assert.Equal((Text, UtteranceOutcome.Failed, failure),
            (rig.Entry(1).RecognizedText, rig.Entry(1).Outcome, rig.Entry(1).Failure));
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.ClipFrames());

        using var retry = rig.Local.HoldPreparation();
        Assert.True(Say(rig, "Second line").Accepted);
        await retry.Entered.WaitAsync(EventWait.Limit);
        retry.Finish();
        rig.Local.WaitForStep<TranslateGiven>();
        rig.Settle();
        Assert.Equal("Second line", FinishTyped(rig, "Second translation").Text);
        rig.Advance(Ms(500));

        Assert.Equal(2, rig.Local.PreparationCount);
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
    }

    [Fact]
    public void SameLanguageVoicesSubmittedWordsDirectly()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        var profile = rig.Settings.Current.SelectedProfile!;
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.Japanese, Language.Japanese, profile.Context).IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.Japanese, "ja-voice-2").IsSaved);
        rig.Settle();
        StartMode(rig);

        Assert.True(Say(rig, Text).Accepted);
        Assert.Equal(new SynthesizeGiven(Text, Language.Japanese, "ja-voice-2"), rig.EndSynthesize());
        rig.Advance(Ms(500));

        Assert.IsType<SynthesizeGiven>(Assert.Single(rig.Local.Steps).Given);
        Assert.Equal(Text, rig.Entry(1).RecognizedText);
        Assert.Null(rig.Entry(1).TranslatedText);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.NotEmpty(rig.ClipFrames());
    }

    // A same-language line waiting behind another is acknowledged on its first revision, which already carries the text
    // it will voice (G17, the G18 entry): it is voiced once its clip is whole, and lines behind it follow.
    [Fact]
    public void A_waiting_same_language_line_acknowledged_early_is_voiced_and_the_queue_moves_on()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        var profile = rig.Settings.Current.SelectedProfile!;
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.English, Language.English, profile.Context).IsSaved);
        rig.Settle();
        StartMode(rig);

        Assert.True(Say(rig, "Wait here").Accepted);
        Assert.True(Say(rig, "I will go first").Accepted);
        Assert.True(Say(rig, "Then you").Accepted);
        foreach (var line in new[] { "Wait here", "I will go first", "Then you" })
        {
            Assert.Equal(line, rig.EndSynthesize(Clip(TypedLevel)).Text);
            rig.Advance(Ms(500));
        }

        Assert.All(new[] { rig.Entry(1), rig.Entry(2), rig.Entry(3) }, entry => Assert.Equal(UtteranceOutcome.Voiced, entry.Outcome));
    }

    // A line the page sent from a headphone test never reaches the call: once the test gave way to translating it is
    // refused (G29: "No test ... reaches the virtual microphone").
    [Fact]
    public void A_line_sent_from_a_test_that_has_given_way_to_translating_is_refused()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        StartMode(rig);

        AssertRefusedWithoutEntry(rig, () => rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string>
        {
            [Intent.SayTextText] = Text,
            [Intent.SayTextTest] = "true",
        })), canSayText: true);
    }

    [Fact]
    public void WaitsForTheTranscriptAcknowledgmentBeforeVoicing()
    {
        using var rig = new DirectionsRig();
        StartTranslating(rig);
        Assert.True(Say(rig, Text).Accepted);
        FinishTyped(rig, Translation);
        var carryingText = rig.Entries.First(entry => entry.Number == 1 && entry.TranslatedText == Translation);

        rig.Advance(Ms(500));
        Assert.Empty(rig.ClipFrames());
        Assert.Null(rig.Entry(1).Delay);

        rig.Acknowledge(1, carryingText.Revision);
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.NotEmpty(rig.ClipFrames());
    }

    [Fact]
    public void EngineFailureSoundsAndTheNextTypedLineProceeds()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = StartTranslating(rig);
        Assert.True(Say(rig, Text).Accepted);
        Assert.True(Say(rig, "Try again").Accepted);
        const string cause = "The provider could not be reached.";
        rig.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, cause);
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(new StepFailure(FailureCause.ProviderUnreachable, cause), rig.Entry(1).Failure);
        HeardCues.AssertCue(ProductSound.Failure, Signals.Channel(headphones.HandedToEveryStream, 2, 0), tolerance: 1e-4f);
        Assert.Empty(rig.ClipFrames());

        Assert.Equal("Try again", FinishTyped(rig, "Again, please").Text);
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal([Text, "Try again"], rig.Given<TranslateGiven>().Select(step => step.Text));
    }

    [Fact]
    public void CancelWhileWaitingKeepsTheTypedTextMarkedNotVoiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        rig.Hold();
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.True(Say(rig, Text).Accepted);
        rig.Cancel();
        rig.Advance(Ms(500));

        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.True(rig.View.CanSayText);
        Assert.Equal(Text, rig.Entry(2).RecognizedText);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.DoesNotContain(2, rig.Withdrawn);
        Assert.Empty(rig.Given<TranslateGiven>());
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void CancelWhileVoicingCutsTheTypedClipShort()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Assert.True(Say(rig, Text).Accepted);
        rig.EndTranslate(Translation);
        rig.EndSynthesize(new SynthesizedClip(Signals.Constant(TypedLevel, Ms(3000), 48_000), 48_000));
        rig.Advance(Ms(200));
        Assert.NotEmpty(rig.ClipFrames());
        Assert.NotNull(rig.Entry(1).Delay);
        rig.Cancel();
        rig.Advance(Ms(3100));

        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.Equal(Translation, rig.Entry(1).TranslatedText);
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.InRange(rig.ClipFrames().Count, 1, 3 * 48_000 - 1);
        Assert.Equal(0, rig.View.RecentConversation.Count);
    }

    [Fact]
    public void DelayMeasuresFromTypedSubmissionToFirstSound()
    {
        using var rig = new DirectionsRig();
        StartTranslating(rig);
        var submitted = rig.Clock.Now;
        Assert.True(Say(rig, Text).Accepted);
        rig.Advance(Ms(400));
        FinishTyped(rig, Translation);
        rig.Advance(Ms(300));
        rig.Acknowledge(1);
        rig.Advance(Ms(500));

        var cable = rig.Cable!;
        var firstSample = Array.FindIndex(cable.Handed, sample => sample != 0);
        Assert.True(firstSample >= 0);
        var started = cable.InstantOfFrame(firstSample / cable.Format.Channels);
        Assert.Equal(started - submitted, rig.Entry(1).Delay);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void LagLimitExpiresFromSubmissionEvenWhileWaitingInTheQueue()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(LagLimit);
        StartMode(rig);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        var submitted = rig.Clock.Now;
        Assert.True(Say(rig, Text).Accepted);
        rig.Clock.Advance(submitted + Ms(LagLimit + 1) - rig.Clock.Now);
        rig.Settle();
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        rig.EndRecognize("Older speech");
        rig.EndTranslate("Older translation");
        rig.EndSynthesize(Clip(SpokenLevel));
        rig.Advance(Ms(500));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(Text, rig.Entry(2).RecognizedText);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(2).Delay);
        Assert.Equal(Enumerable.Repeat(SpokenLevel, 4800), rig.ClipFrames());
    }

    [Fact]
    public void VoicedTypedTurnEntersTheNextTranslationContext()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Assert.True(Say(rig, Text).Accepted);
        Assert.Empty(FinishTyped(rig, Translation).Conversation);
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        Assert.True(Say(rig, "Another line").Accepted);
        Assert.Equal([new ConversationTurn(Direction.Outgoing, Text, Translation)], rig.EndTranslate("Another translation").Conversation);
    }

    [Fact]
    public void QueuedTypedLineKeepsTheSpeedSetAtSubmission()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        rig.Settle();
        Assert.True(Say(rig, "First line").Accepted);
        Assert.True(Say(rig, Text).Accepted);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Fastest).IsSaved);
        rig.Settle();

        FinishTyped(rig, "First translation");
        rig.Advance(Ms(500));
        Assert.Equal(Text, rig.EndTranslate(Translation).Text);
        Assert.Equal(VoiceSpeed.Slowest, rig.EndSynthesize().Speed);
        rig.Advance(Ms(500));

        Assert.True(Say(rig, "Third line").Accepted);
        rig.EndTranslate("Third translation");
        Assert.Equal(VoiceSpeed.Fastest, rig.EndSynthesize().Speed);
    }

    [Fact]
    public void HeadphoneTestVoicesLateWithoutCableSoundOrConversation()
    {
        using var rig = new DirectionsRig();
        var headphones = rig.MakeEverythingPresentUnderLagLimit(LagLimit);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Slower).IsSaved);
        rig.Settle();
        StartTest(rig);

        Assert.True(rig.View.CanSayText);
        Assert.True(Say(rig, Text).Accepted);
        Assert.Equal(Text, rig.EndTranslate(Translation).Text);
        Assert.Equal(new SynthesizeGiven(Translation, Language.English, "en-voice-2", Speed: VoiceSpeed.Slower),
            rig.EndSynthesize(Clip(TypedLevel)));
        rig.Advance(Ms(LagLimit + 200));
        rig.Acknowledge(1);
        rig.Advance(Ms(500));

        Assert.True(rig.Entry(1).IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.True(rig.Entry(1).Delay > Ms(LagLimit));
        Assert.Contains(headphones.HandedToEveryStream, sample => sample < -0.1f);
        Assert.Empty(rig.ClipFrames());
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Equal(0, rig.View.RecentConversation.Count);
        StartMode(rig);
        Assert.True(Say(rig, "After the test").Accepted);
        Assert.Empty(rig.EndTranslate("In the call").Conversation);
    }

    [Fact]
    public void VoicedTypedEntryIsOfferedForReplay()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = StartTranslating(rig);
        Assert.True(Say(rig, Text).Accepted);
        FinishTyped(rig, Translation);
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([1], rig.Replay!.Available);
        var cableFrames = rig.ClipFrames().Count;
        var headphoneSamples = headphones.HandedToEveryStream.Length;

        Assert.True(rig.Ask(new Intent(Intent.ReplayEntryName, new Dictionary<string, string> { ["number"] = "1" })).Accepted);
        rig.Advance(Ms(500));

        Assert.Contains(headphones.HandedToEveryStream[headphoneSamples..], sample => sample < -0.1f);
        Assert.Equal(cableFrames, rig.ClipFrames().Count);
        Assert.Single(rig.Given<SynthesizeGiven>());
    }

    private static void AssertRefusedWithoutEntry(DirectionsRig rig, Func<IntentAnswer> submit, bool canSayText)
    {
        Assert.Equal(canSayText, rig.View.CanSayText);
        Assert.False(submit().Accepted);
        rig.Advance(Ms(500));
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.ClipFrames());
    }

    private static void AssertSpokenThenTyped(DirectionsRig rig, int speechPhase = 0)
    {
        if (speechPhase < 1)
        {
            rig.EndRecognize("Older speech");
        }

        if (speechPhase < 2)
        {
            Assert.Equal("Older speech", rig.EndTranslate("Older translation").Text);
        }

        rig.EndSynthesize(Clip(SpokenLevel));
        rig.Advance(Ms(500));
        Assert.Equal(Text, FinishTyped(rig, Translation).Text);
        rig.Advance(Ms(500));

        Assert.Equal("Older speech", rig.Entry(1).RecognizedText);
        Assert.Equal(Text, rig.Entry(2).RecognizedText);
        Assert.All(new[] { rig.Entry(1), rig.Entry(2) }, entry => Assert.Equal(UtteranceOutcome.Voiced, entry.Outcome));
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(Enumerable.Repeat(SpokenLevel, 4800).Concat(Enumerable.Repeat(TypedLevel, 4800)), rig.ClipFrames());
    }

    private static TranslateGiven FinishTyped(DirectionsRig rig, string translation)
    {
        var given = rig.EndTranslate(translation);
        Assert.Equal(translation, rig.EndSynthesize(Clip(TypedLevel)).Text);
        return given;
    }

    private static StandInEndpoint StartTranslating(DirectionsRig rig)
    {
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null);
        StartMode(rig);
        return headphones;
    }

    private static void StartMode(DirectionsRig rig) =>
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

    private static void StartTest(DirectionsRig rig) =>
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);

    private static IntentAnswer Say(DirectionsRig rig, string text) =>
        rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = text }));

    private static SynthesizedClip Clip(float level) => new(Signals.Constant(level, Ms(100), 48_000), 48_000);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
