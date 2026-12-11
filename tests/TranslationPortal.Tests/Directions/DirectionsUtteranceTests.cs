using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// A push-to-talk hold while translating becomes one utterance (G8, the G8 entry), stamped at its press (G1, G16, the
/// stamp entry), taken through the engine's three steps (G17, G19), and the microphone carried during it only as the
/// original volume says (G26).
/// </summary>
public sealed class DirectionsUtteranceTests
{
    [Fact]
    public void AQueuedPacketFromThePreviousMicrophoneStillBelongsToItsHold()
    {
        using var rig = new DirectionsRig();
        var first = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var second = rig.AddMicrophone("second-mic", "Second microphone", DirectionsRig.Mono16k);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        var firstSound = Signals.Constant(0.125f, TimeSpan.FromMilliseconds(100), 16_000);
        var secondSound = Signals.Constant(0.25f, TimeSpan.FromMilliseconds(100), 16_000);
        first.Feed(firstSound);

        using var viewInProgress = new ManualResetEventSlim();
        using var releaseView = new ManualResetEventSlim();
        rig.AfterView = view =>
        {
            if (view.TranslatingCarriesOwnVoice)
            {
                viewInProgress.Set();
                releaseView.Wait();
            }
        };
        try
        {
            Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
            Assert.True(viewInProgress.Wait(EventWait.Limit));
            Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice(second.Endpoint.Id, second.Endpoint.Name)).IsSaved);
            // The old device's blocks are handed in behind the committed choice, before Audio applies it.
            rig.Edge.AfterCapture = null;
            rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        }
        finally
        {
            releaseView.Set();
        }

        rig.Settle();
        rig.AfterView = null;
        rig.Edge.AfterCapture = rig.Settle;
        second.Feed(secondSound);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        Assert.Equal([.. firstSound, .. secondSound], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
    }

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    // Audio drops what it had not handed to the endpoint when the gain becomes 0 (the G6 entry): a few blocks at most.
    private static readonly TimeSpan DroppedTail = TimeSpan.FromMilliseconds(40);

    [Fact]
    public void A_key_already_down_when_translating_begins_gives_no_utterance_and_carries_nothing_and_the_next_press_does()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(1.0).IsSaved);
        rig.Switch(OutgoingMode.PassThrough);
        var fedFrom = microphone.Feed(Signals.Stereo(Signals.Ramp(48_000 * 2)));
        rig.Advance(0.2 * Second);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.2 * Second);
        var translatingFrom = rig.Clock.Now;
        rig.Press(HotkeyAction.PassThrough);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Advance(0.3 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);

        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Empty(rig.Entries);
        var latest = rig.CarriedCaptureInstants(fedFrom, gain: 1.0).Max();
        Assert.True(latest < translatingFrom, $"A sample captured {(latest - translatingFrom).TotalMilliseconds} ms into translating was carried.");

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.2 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.1 * Second);
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal([1], rig.Entries.Select(entry => entry.Number).Distinct());
    }

    [Fact]
    public void A_hold_with_ten_seconds_of_silence_in_its_middle_is_recognized_once_with_every_sample()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);
        var tone = Signals.Tone(440, 0.3, Second, 16_000);
        float[] signal = [.. tone, .. new float[16_000 * 10], .. tone];

        var fedFrom = microphone.Feed(signal);
        Assert.Equal(rig.Clock.Now, fedFrom);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(12 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.1 * Second);

        var recognized = Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(signal, recognized.Samples);
    }

    [Fact]
    public void The_utterance_is_exactly_the_samples_captured_from_the_press_to_the_release_though_the_release_comes_before_its_block()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);
        var ramp = Signals.Ramp(16_000 * 2);
        var fedFrom = microphone.Feed(ramp);

        // Both key events fall inside a 10 ms period, before the block holding it has been captured whole.
        rig.Advance(0.1 * Second + TimeSpan.FromTicks(33_300));
        var pressedAt = rig.Clock.Now;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second + TimeSpan.FromTicks(41_700));
        var releasedAt = rig.Clock.Now;
        rig.Release(HotkeyAction.PushToTalk);
        Assert.Empty(rig.Given<RecognizeGiven>());
        rig.Advance(0.1 * Second);

        var expected = ramp.Where((_, frame) => fedFrom.PlusFrames(frame, 16_000) is var at && at >= pressedAt && at < releasedAt).ToArray();
        var recognized = Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(expected, recognized.Samples);
    }

    [Fact]
    public void With_the_original_volume_at_half_only_the_hold_is_carried_at_half_and_the_view_says_so_between_holds_too()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Switch(OutgoingMode.Translating);
        Assert.True(rig.View.TranslatingCarriesOwnVoice);
        var fedFrom = microphone.Feed(Signals.Stereo(Signals.Ramp(48_000 * 3)));
        rig.Advance(0.5 * Second);

        var pressedAt = rig.Clock.Now;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Second);
        var releasedAt = rig.Clock.Now;
        rig.Release(HotkeyAction.PushToTalk);
        Assert.True(rig.View.TranslatingCarriesOwnVoice);
        rig.Advance(Second);

        var carried = rig.CarriedCaptureInstants(fedFrom, gain: 0.5);
        Assert.All(carried, at => Assert.True(at >= pressedAt && at < releasedAt, $"A sample captured {(at - pressedAt).TotalMilliseconds} ms from the press was carried."));
        Assert.True(carried.Count >= (Second - DroppedTail).TotalSeconds * 48_000, $"Only {carried.Count} frames of the hold were carried.");
        Assert.All(rig.Views.Where(view => view.Mode == OutgoingMode.Translating), view => Assert.True(view.TranslatingCarriesOwnVoice));
    }

    [Fact]
    public void A_volume_saved_during_a_hold_governs_the_rest_of_that_hold()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Switch(OutgoingMode.Translating);
        microphone.Feed(Signals.Constant(0.4f, 3 * Second, 48_000, 2));
        rig.Advance(0.2 * Second);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(1.0).IsSaved);
        rig.Settle();
        rig.Advance(0.5 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Second);

        var carried = Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0).Where(sample => sample != 0).ToList();
        Assert.All(carried, sample => Assert.True(sample is 0.2f or 0.4f, $"{sample} is neither half nor full level."));
        var lastHalf = carried.LastIndexOf(0.2f);
        var firstFull = carried.IndexOf(0.4f);
        Assert.True(lastHalf >= 0 && firstFull > lastHalf, "The new volume did not follow the old one.");
        Assert.InRange(lastHalf + 1, (0.5 * Second - DroppedTail).TotalSeconds * 48_000, 0.5 * 48_000);
        Assert.InRange(carried.Count - firstFull, (0.5 * Second - DroppedTail).TotalSeconds * 48_000, 0.5 * 48_000);
    }

    [Fact]
    public void At_silent_nothing_of_the_microphone_is_carried_in_a_hold_and_the_view_does_not_say_it_is()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        Assert.False(rig.View.TranslatingCarriesOwnVoice);
        microphone.Feed(Signals.Stereo(Signals.Ramp(48_000 * 2)));
        rig.Advance(0.2 * Second);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);

        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Settle();
        Assert.True(rig.View.TranslatingCarriesOwnVoice);
        rig.Switch(OutgoingMode.PassThrough);
        Assert.False(rig.View.TranslatingCarriesOwnVoice);
    }

    [Fact]
    public void Every_step_uses_the_engine_profile_and_voice_as_they_stood_at_the_press()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var profile = rig.Settings.Current.SelectedProfileId!;
        rig.Gemini.SetReady(true);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        rig.Switch(OutgoingMode.Translating);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);
        Assert.True(rig.Settings.EditProfile(profile, "Changed", Language.MandarinChinese, Language.Japanese, "Changed context.").IsSaved);
        rig.ChooseEngine(EngineName.Gemini);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-1").IsSaved);
        rig.Settle();
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Advance(0.2 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.1 * Second);

        Assert.Equal(Language.Japanese, rig.EndRecognize("recognized").Language);
        Assert.Equal(
            new TranslateGiven("recognized", Language.Japanese, Language.English, "We are playing Apex Legends.", []),
            rig.EndTranslate("translated"),
            TranslateGivenComparer.Instance);
        Assert.Equal(new SynthesizeGiven("translated", Language.English, "en-voice-2"), rig.EndSynthesize());
        Assert.Empty(rig.Gemini.Steps);

        // The next press takes the choices as they now stand (G1, G16).
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.2 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.1 * Second);
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Gemini.Steps).Given);
        Assert.Equal(Language.MandarinChinese, rig.EndRecognize("again").Language);
        Assert.Equal(3, rig.Local.Steps.Count);
    }

    [Theory]
    [InlineData(null, "en-voice-1")]
    [InlineData("en-voice-2", "en-voice-2")]
    [InlineData("en-voice-9", "en-voice-1")]
    public void The_voice_is_the_one_chosen_for_the_calls_language_when_the_engine_offers_it_and_otherwise_its_default(string? chosen, string sent)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        if (chosen is not null)
        {
            Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, chosen).IsSaved);
        }

        rig.Switch(OutgoingMode.Translating);
        Hold(rig);
        rig.EndRecognize("recognized");
        rig.EndTranslate("translated");

        Assert.Equal(sent, rig.EndSynthesize().Voice);
    }

    // A recognition's no speech is no failure (G19), so it is checked in NoWordsUtteranceTests.
    [Theory]
    [InlineData(0, FailureCause.ProviderUnreachable)]
    [InlineData(0, FailureCause.KeyRejected)]
    [InlineData(0, FailureCause.EngineError)]
    [InlineData(1, FailureCause.ProviderUnreachable)]
    [InlineData(2, FailureCause.KeyRejected)]
    [InlineData(2, FailureCause.EngineError)]
    public void A_failed_step_ends_its_utterance_failed_with_its_cause_unretried_and_the_next_hold_is_attempted(int failing, FailureCause cause)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);
        Hold(rig);

        const string sentence = "The engine could not serve this utterance.";
        if (failing == 0)
        {
            rig.FailStep<RecognizeGiven>(cause, sentence);
        }
        else
        {
            rig.EndRecognize("recognized");
            if (failing == 1)
            {
                rig.FailStep<TranslateGiven>(cause, sentence);
            }
            else
            {
                rig.EndTranslate("translated");
                rig.FailStep<SynthesizeGiven>(cause, sentence);
            }
        }

        rig.Advance(Second);
        Assert.Equal([1, failing >= 1 ? 1 : 0, failing >= 2 ? 1 : 0], StepCounts(rig));
        var entry = rig.Entry(1);
        Assert.Equal(UtteranceOutcome.Failed, entry.Outcome);
        Assert.Equal(new StepFailure(cause, sentence), entry.Failure);
        Assert.Equal(failing >= 1 ? "recognized" : null, entry.RecognizedText);
        Assert.Equal(failing >= 2 ? "translated" : null, entry.TranslatedText);

        Hold(rig);
        rig.EndRecognize("again");
        rig.EndTranslate("once more");
        Assert.Equal("once more", rig.EndSynthesize().Text);
        Assert.Equal([2, failing >= 1 ? 2 : 1, failing >= 2 ? 2 : 1], StepCounts(rig));
        Assert.Null(rig.Entry(2).Outcome);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
    }

    [Fact]
    public void A_hold_released_while_an_earlier_utterance_is_in_its_steps_is_kept_and_follows_it_in_order()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);
        microphone.Feed(Signals.Constant(0.1f, 0.3 * Second, 16_000));
        Hold(rig);
        microphone.Feed(Signals.Constant(0.2f, 0.3 * Second, 16_000));
        Hold(rig);

        var first = rig.EndRecognize("first");
        rig.EndTranslate("FIRST");
        rig.EndSynthesize();
        var second = rig.EndRecognize("second");
        rig.EndTranslate("SECOND");
        rig.EndSynthesize();

        Assert.Contains(0.1f, first.Samples);
        Assert.DoesNotContain(0.2f, first.Samples);
        Assert.Contains(0.2f, second.Samples);
        Assert.DoesNotContain(0.1f, second.Samples);
        Assert.Equal(("first", "FIRST"), (rig.Entry(1).RecognizedText, rig.Entry(1).TranslatedText));
        Assert.Equal(("second", "SECOND"), (rig.Entry(2).RecognizedText, rig.Entry(2).TranslatedText));
    }

    [Fact]
    public void Leaving_translating_during_a_hold_discards_it_and_its_release_leaves_pass_through_carrying_the_microphone()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        var fedFrom = microphone.Feed(Signals.Stereo(Signals.Ramp(48_000 * 2)));
        rig.Advance(0.2 * Second);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);
        rig.Switch(OutgoingMode.PassThrough);
        rig.Advance(0.2 * Second);
        var releasedAt = rig.Clock.Now;
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);

        var latest = rig.CarriedCaptureInstants(fedFrom, gain: 1.0).Max();
        Assert.True(latest > releasedAt + (0.3 * Second), "Pass-through stopped carrying the microphone at the release.");
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    /// <summary>A hold of 0.3 s, with the block holding its end handled.</summary>
    private static void Hold(DirectionsRig rig)
    {
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.05 * Second);
    }

    private static int[] StepCounts(DirectionsRig rig) =>
        [rig.Given<RecognizeGiven>().Count, rig.Given<TranslateGiven>().Count, rig.Given<SynthesizeGiven>().Count];

    /// <summary>Compares what <c>translate</c> was given, the conversation by its turns.</summary>
    private sealed class TranslateGivenComparer : IEqualityComparer<TranslateGiven>
    {
        public static readonly TranslateGivenComparer Instance = new();

        public bool Equals(TranslateGiven? x, TranslateGiven? y) =>
            x is not null && y is not null
            && (x.Text, x.From, x.To, x.Context) == (y.Text, y.From, y.To, y.Context)
            && x.Conversation.SequenceEqual(y.Conversation);

        public int GetHashCode(TranslateGiven obj) => obj.Text.GetHashCode(StringComparison.Ordinal);
    }
}
