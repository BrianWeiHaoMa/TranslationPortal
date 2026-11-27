using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// When Directions says an engine is no longer needed (the stamp entry, T2): not while an utterance or test stamped with
/// it remains or a press can still take its stamp, once when none does, and not when it is selected again first.
/// </summary>
public sealed class EngineUseTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void An_engine_no_utterance_names_is_released_once_another_is_selected()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();

        Assert.Equal([EngineName.Local], rig.Released);
        rig.Advance(Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_held_local_utterance_keeps_the_local_engine_until_it_is_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();
        rig.Advance(2 * Second);
        Assert.Empty(rig.Released);

        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        Assert.Empty(rig.Released);
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([EngineName.Local], rig.Released);
        Assert.Empty(rig.Gemini.Steps);
    }

    [Fact]
    public void A_test_under_way_keeps_the_local_engine_until_it_ends()
    {
        using var rig = new DirectionsRig(withCable: false) { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        rig.Gemini.SetReady(true);
        Assert.True(rig.Ask(new Intent("start-headphone-test", new Dictionary<string, string>())).Accepted);
        rig.WaitForView(view => view.HeadphoneTest.AwaitingHold);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(300));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(rig.Entry(1).IsTest);

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();
        rig.Advance(2 * Second);
        Assert.Empty(rig.Released);

        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        Assert.Empty(rig.Released);
        rig.EndSynthesize();
        rig.Advance(Second);

        Assert.NotNull(rig.Entry(1).Outcome);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void Selecting_the_engine_again_before_its_utterance_ends_releases_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        rig.Hold();

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();
        rig.ChooseEngine(EngineName.Local);
        rig.Settle();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        rig.Advance(2 * Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([EngineName.Gemini], rig.Released);
    }

    [Fact]
    public void A_press_that_can_still_take_the_earlier_stamp_keeps_its_engine_and_one_arriving_after_a_release_is_served_by_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        rig.Advance(Second);
        var beforeSelection = rig.Clock.Now;
        rig.Advance(TimeSpan.FromMilliseconds(100));

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();
        Assert.Empty(rig.Released);
        rig.Advance(2 * Second);
        Assert.Equal([EngineName.Local], rig.Released);

        // A press read before the selection, handed after the release: stamped with the local engine all the same.
        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Press, beforeSelection);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(300));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
        Assert.Empty(rig.Gemini.Steps);
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        Assert.Equal([EngineName.Local], rig.Released);
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([EngineName.Local, EngineName.Local], rig.Released);
    }

    [Fact]
    public void Open_mic_begun_after_a_release_takes_no_stamp_from_before_it_and_releases_nothing_again()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        rig.Advance(Second);
        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();
        rig.Advance(2 * Second);
        Assert.Equal([EngineName.Local], rig.Released);

        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        rig.Advance(Second);

        Assert.Equal([EngineName.Local], rig.Released);
    }
}
