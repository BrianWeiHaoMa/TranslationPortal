using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Where an entry's delay went (G18's delay, taken apart): each engine step's time read from the one clock (R7) as the
/// stand-in clock is moved (R8), the translation absent when nothing is translated (G17), the rest of the delay spent
/// waiting, the delay itself unchanged (the G15/G27 entry), where the local models served the steps, and all of it
/// carried by the entry and sent again after a page recovery (G18), for outgoing, test and incoming utterances.
/// </summary>
public sealed class UtteranceTimingsTests
{
    private const int Rate = CapturedBlock.SampleRate;

    [Fact]
    public void An_outgoing_entry_carries_each_steps_clock_time_and_the_wait_that_makes_up_the_rest_of_its_delay()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        var released = rig.Hold();
        var recognitionAtLatest = rig.Clock.Now;

        rig.Advance(Ms(400));
        rig.EndRecognize("右に敵が二人いる");
        rig.Advance(Ms(1300));
        rig.EndTranslate("Two enemies on the right");
        rig.Advance(Ms(300));
        rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, Ms(500)));
        rig.Advance(Ms(200));
        Assert.All(rig.Entries, entry => Assert.Null(entry.Steps));
        rig.Acknowledge(1);
        rig.Advance(Ms(100));

        var entry = rig.Entry(1);
        var steps = Assert.IsType<StepTimes>(entry.Steps);
        var startFrame = Signals.FirstAbove(Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0), 0.01f);
        Assert.Equal(rig.Cable.InstantOfFrame(startFrame) - released, entry.Delay);
        Assert.InRange(steps.Recognize, Ms(400), Ms(400) + (recognitionAtLatest - released));
        Assert.Equal(Ms(1300), steps.Translate);
        Assert.Equal(Ms(300), steps.Synthesize);
        Assert.True(steps.Waited >= Ms(200), $"waited {steps.Waited}");
        Assert.Equal(entry.Delay, steps.Recognize + steps.Translate!.Value + steps.Synthesize + steps.Waited);
        Assert.Null(steps.Hardware);

        rig.Advance(Ms(800));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(steps, rig.Entry(1).Steps);
        Assert.Equal(entry.Delay, rig.Entry(1).Delay);
    }

    [Fact]
    public void A_same_language_entry_has_no_translation_time_on_the_entry_or_the_wire()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.SelectNewProfile(Language.Japanese, Language.Japanese);
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.Advance(Ms(400));
        rig.EndRecognize("右に敵が二人いる");
        rig.Advance(Ms(300));
        rig.EndSynthesize();
        rig.Acknowledge(1);
        rig.Advance(Ms(100));

        var steps = Assert.IsType<StepTimes>(rig.Entry(1).Steps);
        Assert.Null(steps.Translate);
        Assert.Equal(Ms(300), steps.Synthesize);
        Assert.Equal(rig.Entry(1).Delay, steps.Recognize + steps.Synthesize + steps.Waited);
        var wire = JsonNode.Parse(WindowMessages.Entry(rig.Entry(1)))!["steps"]!;
        Assert.Null(wire["translateMilliseconds"]);
        Assert.Equal(300, (long)wire["synthesizeMilliseconds"]!);
    }

    [Fact]
    public void An_utterance_queued_behind_an_earlier_ones_steps_and_voice_shows_that_wait()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.Hold();
        rig.Advance(Ms(500));
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, Ms(1000)));
        rig.Acknowledge(1);
        rig.Advance(Ms(200));
        rig.EndRecognize("二つ目");
        rig.Advance(Ms(100));
        rig.EndTranslate("Second");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.6f, Ms(300)));
        rig.Acknowledge(2);
        rig.Advance(Ms(1600));

        var second = rig.Entry(2);
        Assert.Equal(UtteranceOutcome.Voiced, second.Outcome);
        var steps = Assert.IsType<StepTimes>(second.Steps);
        Assert.Equal(Ms(200), steps.Recognize);
        Assert.Equal(Ms(100), steps.Translate);
        Assert.Equal(TimeSpan.Zero, steps.Synthesize);
        // Behind the first's 500 ms recognition and most of its one-second clip.
        Assert.True(steps.Waited > Ms(1000), $"waited {steps.Waited}");
        Assert.Equal(second.Delay, steps.Recognize + steps.Translate!.Value + steps.Synthesize + steps.Waited);
    }

    [Fact]
    public void A_cut_short_entry_keeps_the_steps_it_had_when_its_voice_started()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.Advance(Ms(250));
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, Ms(2000)));
        rig.Advance(Ms(300));
        var started = rig.Entry(1).Steps;
        Assert.NotNull(started);

        rig.Cancel();
        rig.Advance(Ms(200));
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(started, rig.Entry(1).Steps);
    }

    [Fact]
    public void A_headphone_test_entry_carries_its_steps()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Hold();
        rig.Advance(Ms(300));
        rig.EndRecognize("テスト");
        rig.Advance(Ms(700));
        rig.EndTranslate("Testing");
        rig.Advance(Ms(100));
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        var entry = rig.Entry(1);
        Assert.True(entry.IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, entry.Outcome);
        var steps = Assert.IsType<StepTimes>(entry.Steps);
        Assert.Equal(Ms(700), steps.Translate);
        Assert.Equal(Ms(100), steps.Synthesize);
        Assert.Equal(entry.Delay, steps.Recognize + steps.Translate!.Value + steps.Synthesize + steps.Waited);
    }

    [Fact]
    public void An_incoming_entry_carries_its_steps_and_a_late_acknowledgment_as_waiting()
    {
        using var rig = new DirectionsRig();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(250).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate), .. new float[Rate]]);
        rig.Advance(Ms(1500));
        Assert.Equal(Direction.Incoming, rig.Entry(1).Direction);

        rig.Advance(Ms(600));
        rig.EndRecognize("Nice, let's push now");
        rig.Advance(Ms(900));
        rig.EndTranslate("いいね、今押そう");
        rig.Advance(Ms(200));
        rig.EndSynthesize();
        rig.Advance(Ms(1000));
        rig.Acknowledge(1);
        rig.Advance(Ms(100));

        var entry = rig.Entry(1);
        var steps = Assert.IsType<StepTimes>(entry.Steps);
        Assert.Equal(Ms(900), steps.Translate);
        Assert.Equal(Ms(200), steps.Synthesize);
        Assert.True(steps.Waited >= Ms(1000), $"waited {steps.Waited}");
        Assert.Equal(entry.Delay, steps.Recognize + steps.Translate!.Value + steps.Synthesize + steps.Waited);
    }

    [Fact]
    public void A_local_utterance_keeps_where_its_steps_were_served_and_counts_mixed_placement_as_the_processor()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);

        rig.Hold();
        rig.Steps.EndRecognize("一つ目", LocalModelsHardware.GraphicsCard);
        rig.Steps.EndTranslate("First", LocalModelsHardware.ProcessorAfterCardFailed);
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        rig.Hold();
        rig.Steps.EndRecognize("二つ目", LocalModelsHardware.ProcessorWithoutCard);
        rig.Steps.EndTranslate("Second", LocalModelsHardware.GraphicsCard);
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        rig.Hold();
        rig.Steps.EndRecognize("三つ目", LocalModelsHardware.GraphicsCard);
        rig.Steps.EndTranslate("Third", LocalModelsHardware.GraphicsCard);
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        Assert.Equal(LocalModelsHardware.ProcessorAfterCardFailed, rig.Entry(1).Steps!.Hardware);
        Assert.Equal(LocalModelsHardware.ProcessorWithoutCard, rig.Entry(2).Steps!.Hardware);
        Assert.Equal(LocalModelsHardware.GraphicsCard, rig.Entry(3).Steps!.Hardware);
        Assert.Equal("processor-card-failed", (string?)JsonNode.Parse(WindowMessages.Entry(rig.Entry(1)))!["steps"]!["hardware"]);
        Assert.Equal("graphics-card", (string?)JsonNode.Parse(WindowMessages.Entry(rig.Entry(3)))!["steps"]!["hardware"]);
    }

    [Fact]
    public void A_recovered_page_is_sent_every_entry_again_with_the_same_steps_and_engine()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.Advance(Ms(400));
        rig.Steps.EndRecognize("右に敵が二人いる", LocalModelsHardware.GraphicsCard);
        rig.Advance(Ms(1300));
        rig.Steps.EndTranslate("Two enemies on the right", LocalModelsHardware.GraphicsCard);
        rig.EndSynthesize();
        rig.Advance(Ms(400));
        var before = WindowMessages.Entry(rig.Entry(1));
        var published = rig.Entries.Count;

        rig.Directions.HandPageLoaded(1);
        rig.Settle();

        Assert.True(rig.Entries.Count > published);
        var replayed = JsonNode.Parse(WindowMessages.Entry(rig.Entry(1)))!;
        Assert.Equal(before, replayed.ToJsonString());
        Assert.Equal(1300, (long)replayed["steps"]!["translateMilliseconds"]!);
        Assert.Equal("graphics-card", (string?)replayed["steps"]!["hardware"]);
        Assert.Equal("local", (string?)replayed["engine"]);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
