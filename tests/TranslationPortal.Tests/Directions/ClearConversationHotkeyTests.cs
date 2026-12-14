using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The clear-memory hotkey empties the recent conversation as the main window's control does, at its press, whatever is
/// held: speech already begun stays out and speech begun after enters (G11, G24). Its eighth sound answers the hotkey
/// alone, never the window's controls (G30); its silencing groups and cue volume are pinned in <see cref="SoundGroupTests"/>.
/// </summary>
public sealed class ClearConversationHotkeyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_nothing_held_the_press_keeps_call_speech_already_begun_out_and_admits_the_next(bool listening)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var app = StartIncoming(rig, listening);
        Speak(app, rig);
        Assert.Equal((0, true), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CanEmpty));

        rig.Press(HotkeyAction.ClearConversation);
        rig.Release(HotkeyAction.ClearConversation);
        Assert.False(rig.View.RecentConversation.CanEmpty);
        FinishIncoming(rig, listening, "begun before", "前");
        Assert.Equal(0, rig.View.RecentConversation.Count);

        Speak(app, rig);
        FinishIncoming(rig, listening, "begun after", "後");
        Assert.Equal(1, rig.View.RecentConversation.Count);
    }

    [Fact]
    public void The_press_keeps_an_outgoing_hold_in_flight_and_what_it_was_given_out()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        VoiceHold(rig, "first", 1);
        Assert.Equal(1, rig.View.RecentConversation.Count);

        rig.Hold();
        rig.EndRecognize("begun before");
        rig.Press(HotkeyAction.ClearConversation);
        Assert.Equal((0, false), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CanEmpty));
        rig.EndTranslate("in flight");
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(0, rig.View.RecentConversation.Count);

        rig.Release(HotkeyAction.ClearConversation);
        rig.Hold();
        rig.EndRecognize("begun after");
        Assert.Empty(Assert.IsType<TranslateGiven>(rig.OpenStep<TranslateGiven>().Given).Conversation);
    }

    [Fact]
    public void The_press_cuts_off_at_its_own_instant_so_a_hold_pressed_after_it_enters_though_handled_late()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        VoiceHold(rig, "first", 1);

        // Hotkeys stamps each key at its instant; Directions, busy, handles both a moment later, in order.
        rig.Advance(Ms(200));
        rig.Directions.HandKey(HotkeyAction.ClearConversation, KeyMotion.Press, rig.Clock.Now - Ms(100));
        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Press, rig.Clock.Now - Ms(50));
        rig.Settle();
        rig.Advance(Ms(300));
        rig.Release(HotkeyAction.PushToTalk);
        rig.EndRecognize("pressed after the clear");
        Assert.Empty(Assert.IsType<TranslateGiven>(rig.OpenStep<TranslateGiven>().Given).Conversation);
        rig.EndTranslate("pressed after the clear");
        rig.EndSynthesize();
        rig.Advance(Ms(500));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(1, rig.View.RecentConversation.Count);
    }

    [Fact]
    public void Only_the_press_empties_so_speech_begun_while_the_key_is_held_enters()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var app = StartIncoming(rig, listening: true);

        rig.Press(HotkeyAction.ClearConversation);
        Speak(app, rig);
        rig.Release(HotkeyAction.ClearConversation);
        FinishIncoming(rig, listening: true, "begun during the hold", "中");

        Assert.Equal(1, rig.View.RecentConversation.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_windows_controls_empty_without_a_sound(bool withTranscript)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (_, headphones) = rig.MakeIncomingReady();
        rig.Advance(TimeSpan.FromSeconds(1));
        var start = headphones.Handed.Length;

        Assert.True(OutgoingConversationTests.EmptyFromWindow(rig, withTranscript).Accepted);
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));

        rig.Press(HotkeyAction.ClearConversation);
        rig.Advance(TimeSpan.FromSeconds(1));
        HeardCues.AssertCue(ProductSound.ConversationEmptied, Signals.Channel(headphones.Handed[start..], 2, 0), tolerance: 1e-4f);
    }

    [Fact]
    public void Without_headphones_the_press_still_empties()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        VoiceHold(rig, "first", 1);
        Assert.Null(rig.Settings.Current.Headphones);

        rig.Press(HotkeyAction.ClearConversation);

        Assert.Equal((0, false), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CanEmpty));
    }

    private static StandInProcess StartIncoming(DirectionsRig rig, bool listening)
    {
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(listening).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        if (listening)
        {
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }
        else
        {
            Assert.True(rig.SwitchIncoming(true).Accepted);
        }

        rig.Settle();
        return app;
    }

    // Call speech long enough to begin an utterance, then the pause that ends it.
    private static void Speak(StandInProcess app, DirectionsRig rig)
    {
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
    }

    private static void FinishIncoming(DirectionsRig rig, bool listening, string recognized, string translated)
    {
        rig.EndRecognize(recognized);
        if (!listening)
        {
            rig.EndTranslate(translated);
            rig.EndSynthesize();
        }

        rig.Advance(Ms(400));
    }

    private static void VoiceHold(DirectionsRig rig, string text, int number)
    {
        rig.Hold();
        rig.EndRecognize(text);
        rig.EndTranslate(text);
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(number).Outcome);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
