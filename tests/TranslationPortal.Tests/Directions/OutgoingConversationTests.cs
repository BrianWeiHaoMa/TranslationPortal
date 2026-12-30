using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class OutgoingConversationTests
{
    [Fact]
    public void Emptying_preserves_the_transcript_and_issued_requests_and_keeps_speech_already_begun_out()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var first = Turn("first source", "first translation");
        VoiceHold(rig, first, 1);
        Assert.False(rig.Ask(new Intent(Intent.EmptyConversationName, new Dictionary<string, string> { ["unexpected"] = "value" })).Accepted);

        rig.Hold();
        var second = Turn("second source", "second translation");
        rig.EndRecognize(second.RecognizedText);
        var issued = Assert.IsType<TranslateGiven>(rig.OpenStep<TranslateGiven>().Given);
        Assert.Equal([first], issued.Conversation);

        var transcript = rig.Entries.ToArray();
        Assert.True(rig.Ask(new Intent(Intent.EmptyConversationName, new Dictionary<string, string>())).Accepted);
        Assert.Equal(transcript, rig.Entries);
        Assert.Equal([first], issued.Conversation);

        // The second utterance began before the clear: voiced after it, it still never enters (G24).
        rig.EndTranslate(second.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(0, rig.View.RecentConversation.Count);
        rig.Hold();
        var afterEmpty = ConversationGiven(rig, "third source");
        Assert.Empty(afterEmpty.Conversation);
        Assert.Equal([first], issued.Conversation);

        rig.SelectNewProfile(Language.MandarinChinese);
        rig.Cancel();
        rig.EndTranslate("Discarded.");
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "under a new profile").Conversation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Clearing_with_nothing_held_keeps_a_hold_in_flight_out_and_admits_the_next_hold(bool withTranscript)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        rig.Hold();
        var inFlight = Turn("begun before", "in flight");
        rig.EndRecognize(inFlight.RecognizedText);
        Assert.Equal((0, true), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CanEmpty));

        Assert.True(EmptyFromWindow(rig, withTranscript).Accepted);
        rig.Settle();
        Assert.False(rig.View.RecentConversation.CanEmpty);
        rig.EndTranslate(inFlight.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(0, rig.View.RecentConversation.Count);

        // The push-to-talk route kept running through the clear: its next hold is of the new generation (G24).
        var after = Turn("begun after", "admitted");
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, after.RecognizedText).Conversation);
        rig.EndTranslate(after.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(1, rig.View.RecentConversation.Count);
        rig.Hold();
        Assert.Equal([after], ConversationGiven(rig, "following").Conversation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Clearing_keeps_detected_speech_already_begun_out_and_admits_speech_detected_after_it(bool withTranscript)
    {
        const int rate = CapturedBlock.SampleRate;
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(201).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        microphone.Feed([.. SpeechSamples.Vowels(rate), .. new float[rate / 2]]);
        rig.Advance(Ms(1400));
        var before = Turn("detected before", "kept out");
        Assert.Empty(ConversationGiven(rig, before.RecognizedText).Conversation);
        Assert.True(EmptyFromWindow(rig, withTranscript).Accepted);
        rig.EndTranslate(before.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(0, rig.View.RecentConversation.Count);

        var after = Turn("detected after", "admitted");
        microphone.Feed([.. SpeechSamples.Vowels(rate), .. new float[rate / 2]]);
        rig.Advance(Ms(1400));
        Assert.Empty(ConversationGiven(rig, after.RecognizedText).Conversation);
        rig.EndTranslate(after.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(1, rig.View.RecentConversation.Count);

        microphone.Feed([.. SpeechSamples.Vowels(rate), .. new float[rate / 2]]);
        rig.Advance(Ms(1400));
        Assert.Equal([after], ConversationGiven(rig, "following").Conversation);
    }

    [Fact]
    public void Returning_to_the_same_profile_does_not_restore_prior_history_or_admit_an_old_hold()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var original = rig.Settings.Current.SelectedProfile!;
        VoiceHold(rig, Turn("earlier under A", "translated under A"), 1);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        rig.SelectNewProfile(Language.MandarinChinese);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Advance(Ms(40));
        Assert.True(rig.Settings.SelectProfile(original.Id).IsSaved);
        rig.Settle();
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));

        Assert.Equal(original.UserLanguage, rig.EndRecognize("held across two selections").Language);
        var old = rig.EndTranslate("old held translation");
        Assert.Equal(original.Context, old.Context);
        Assert.Empty(old.Conversation);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);

        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "fresh under A").Conversation);
    }

    [Fact]
    public async Task Pending_engine_preparation_preserves_history_and_effective_switch_keeps_local_text_out_of_gemini()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var first = Turn("local source", "local translation");
        VoiceHold(rig, first, 1);
        rig.Gemini.SetReady(true);
        using var pending = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();
        Assert.Equal(EngineName.Local, rig.View.Engine);
        await pending.Entered.WaitAsync(EventWait.Limit);

        rig.Hold();
        rig.EndRecognize("local while preparation is pending");
        Assert.Equal([first], rig.EndTranslate("still local").Conversation);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        pending.Finish();
        rig.WaitForView(view => view.Engine == EngineName.Gemini);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));

        Assert.Empty(rig.Gemini.Steps);
        rig.EndRecognize("local source in flight");
        Assert.Empty(rig.EndTranslate("local translation in flight").Conversation);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Empty(rig.Gemini.Steps);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);

        var cloud = Turn("cloud source", "cloud translation");
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Gemini.Steps).Given);
        rig.EndRecognize(cloud.RecognizedText);
        Assert.Empty(rig.EndTranslate(cloud.TranslatedText!).Conversation);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        rig.Hold();
        Assert.Equal([cloud], ConversationGiven(rig, "next cloud source").Conversation);
    }

    [Fact]
    public void Editing_the_governing_profile_unrelated_saves_and_mode_changes_preserve_eligible_turns()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var first = Turn("first source", "first translation");
        VoiceHold(rig, first, 1);

        var profile = rig.Settings.Current.SelectedProfile!;
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.MandarinChinese, profile.CallLanguage, "edited context").IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        Assert.Equal(Language.MandarinChinese, rig.EndRecognize("next source").Language);
        var next = rig.EndTranslate("next translation");
        Assert.Equal("edited context", next.Context);
        Assert.Equal([first], next.Conversation);
    }

    [Fact]
    public void Deleting_the_governing_profile_discards_recognition_and_clears_the_eligible_history()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, Turn("prior source", "prior translation"), 1);
        rig.Hold();
        Assert.True(rig.Settings.DeleteProfile(rig.Settings.Current.SelectedProfileId!).IsSaved);
        rig.Settle();
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.True(rig.View.TranslatingLacks.HasFlag(OutgoingLacks.Profile));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        rig.EndRecognize("abandoned source");
        Assert.Single(rig.Given<TranslateGiven>());

        rig.SelectNewProfile();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "new source").Conversation);
    }

    [Fact]
    public void Delayed_detection_and_maximum_continuations_use_the_generation_at_their_sample_instants()
    {
        const int rate = CapturedBlock.SampleRate;
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var oldProfile = rig.Settings.Current.SelectedProfile!;
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(201).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        var signal = SpeechSamples.Vowels(40_000);
        microphone.Feed(signal);
        rig.Clock.Advance(Ms(1500));
        Assert.Empty(rig.Entries);
        rig.SelectNewProfile(Language.MandarinChinese);
        rig.Advance(Ms(1600));

        for (var index = 0; index < 3; index++)
        {
            var seen = rig.EndRecognize($"source {index}");
            Assert.Equal(index < 2 ? oldProfile.UserLanguage : Language.MandarinChinese, seen.Language);
            // The first is detected at sample 512 and keeps the sound before it.
            var from = index == 0 ? 0 : 512 + index * rate;
            var to = Math.Min(512 + (index + 1) * rate, signal.Length);
            Assert.Equal(signal[from..to], seen.Samples.Take(to - from));
            Assert.Empty(rig.EndTranslate($"translation {index}").Conversation);
            rig.EndSynthesize();
            rig.Advance(Ms(500));
            Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(index + 1).Outcome);
        }

        microphone.Feed(SpeechSamples.Vowels(rate));
        rig.Advance(Ms(1400));
        Assert.Equal([Turn("source 2", "translation 2")], ConversationGiven(rig, "next detected source").Conversation);
    }

    [Fact]
    public void Default_retention_keeps_exactly_the_last_eight_whole_turns_in_spoken_order()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var turns = Enumerable.Range(1, 10).Select(number => Turn($"source {number}", $"translation {number}")).ToArray();
        for (var index = 0; index < turns.Length; index++)
        {
            VoiceHold(rig, turns[index], index + 1);
        }

        rig.Hold();
        Assert.Equal(turns[2..], ConversationGiven(rig, "eleventh source").Conversation);
    }

    [Fact]
    public void The_text_budget_counts_both_texts_in_utf16_and_evicts_whole_oldest_turns()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var first = Turn("old", new string('a', 1997));
        var second = Turn(new string('b', 1998), "\U0001F600");
        VoiceHold(rig, first, 1);
        VoiceHold(rig, second, 2);

        var overflow = Turn("\U0001F642", "x");
        rig.Hold();
        Assert.Equal([first, second], ConversationGiven(rig, overflow.RecognizedText).Conversation);
        rig.EndTranslate(overflow.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));

        var oversized = Turn(new string('c', 3999), "\U0001F680");
        rig.Hold();
        Assert.Equal([second, overflow], ConversationGiven(rig, oversized.RecognizedText).Conversation);
        rig.EndTranslate(oversized.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(4).Outcome);
        Assert.Equal(oversized.RecognizedText, rig.Entry(4).RecognizedText);
        Assert.Equal(oversized.TranslatedText, rig.Entry(4).TranslatedText);

        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "after the oversized turn").Conversation);
    }

    [Fact]
    public void Changing_or_clearing_or_deleting_the_incoming_profile_empties_conversation_while_editing_it_preserves_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var p1 = rig.Settings.Current.SelectedProfileId!;
        var p2 = rig.Settings.CreateProfile("Incoming A", Language.MandarinChinese, Language.English, "In A").ProfileId!;
        var p3 = rig.Settings.CreateProfile("Incoming B", Language.Japanese, Language.English, "In B").ProfileId!;
        rig.Settle();

        // Turn 1 under P1 (shared).
        var turn1 = Turn("one", "translated one");
        VoiceHold(rig, turn1, 1);

        // Selecting P1 as incoming when P1 already governs incoming keeps shared mode (IncomingProfileId stays null) and preserves conversation.
        Assert.True(rig.Settings.SelectIncomingProfile(p1).IsSaved);
        Assert.Null(rig.Settings.Current.IncomingProfileId);
        rig.Settle();
        rig.Hold();
        Assert.Equal([turn1], ConversationGiven(rig, "still P1").Conversation);
        rig.EndTranslate("still P1 out");
        rig.EndSynthesize();
        rig.Advance(Ms(500));

        // Selecting P2 for incoming changes incoming's effective governing profile -> empties conversation and advances generation.
        Assert.True(rig.Settings.SelectIncomingProfile(p2).IsSaved);
        rig.Settle();
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "after selecting P2").Conversation);
        rig.EndTranslate("t3");
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        var turn3 = Turn("after selecting P2", "t3");

        // Editing P2 in place while it stays selected preserves conversation.
        Assert.True(rig.Settings.EditProfile(p2, "Incoming A edited", Language.MandarinChinese, Language.English, "Updated").IsSaved);
        rig.Settle();
        rig.Hold();
        Assert.Equal([turn3], ConversationGiven(rig, "after editing P2").Conversation);
        rig.EndTranslate("t4");
        rig.EndSynthesize();
        rig.Advance(Ms(500));

        // Switching incoming from P2 to P3 empties conversation.
        Assert.True(rig.Settings.SelectIncomingProfile(p3).IsSaved);
        rig.Settle();
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "after switching to P3").Conversation);
        rig.EndTranslate("t5");
        rig.EndSynthesize();
        rig.Advance(Ms(500));

        // Clearing incoming back to P1 empties conversation.
        Assert.True(rig.Settings.SelectIncomingProfile(null).IsSaved);
        rig.Settle();
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "after clearing incoming").Conversation);
        rig.EndTranslate("t6");
        rig.EndSynthesize();
        rig.Advance(Ms(500));

        // Re-select P2, add a turn, then delete P2 -> returns incoming to P1 and empties conversation.
        Assert.True(rig.Settings.SelectIncomingProfile(p2).IsSaved);
        rig.Settle();
        VoiceHold(rig, Turn("before delete P2", "t7"), 7);
        Assert.True(rig.Settings.DeleteProfile(p2).IsSaved);
        rig.Settle();
        rig.Hold();
        Assert.Empty(ConversationGiven(rig, "after deleting P2").Conversation);
    }

    private static void StartTranslating(DirectionsRig rig)
    {
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
    }

    private static void VoiceHold(DirectionsRig rig, ConversationTurn turn, int number)
    {
        rig.Hold();
        rig.EndRecognize(turn.RecognizedText);
        rig.EndTranslate(turn.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(number).Outcome);
    }

    // The main window's two ways to empty the recent conversation: its own control, or with a transcript clear (G18, G24).
    internal static IntentAnswer EmptyFromWindow(DirectionsRig rig, bool withTranscript) => rig.Ask(withTranscript
        ? new Intent(Intent.ClearTranscriptName, new Dictionary<string, string> { ["emptyConversation"] = "true" })
        : new Intent(Intent.EmptyConversationName, new Dictionary<string, string>()));

    private static TranslateGiven ConversationGiven(DirectionsRig rig, string recognized)
    {
        rig.EndRecognize(recognized);
        return Assert.IsType<TranslateGiven>(rig.OpenStep<TranslateGiven>().Given);
    }

    private static ConversationTurn Turn(string recognized, string translated) => new(Direction.Outgoing, recognized, translated);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
