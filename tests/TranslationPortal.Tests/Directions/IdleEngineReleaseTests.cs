using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The local models leave memory while the app rests (T2): ten minutes after the last route, preparation, utterance,
/// stamp or sample that needed the selected local engine ends, in off or pass-through, Directions releases it once; a
/// deselected one is still released at once; and the next route or voice sample uses it again.
/// </summary>
public sealed class IdleEngineReleaseTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Theory]
    [InlineData(OutgoingMode.Off)]
    [InlineData(OutgoingMode.PassThrough)]
    public void A_resting_local_engine_is_released_once_ten_minutes_after_translating_ends(OutgoingMode rest)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Switch(rest).Accepted);
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);

        Rest(rig, 60 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_run_that_never_used_the_local_engine_releases_it_ten_minutes_after_starting()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();

        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void Incoming_keeps_the_local_engine_until_it_is_turned_off()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.View.Incoming.On);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.SwitchIncoming(false).Accepted);
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void The_headphone_test_keeps_the_local_engine_until_it_ends()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        Rest(rig, 10 * Minute + 2 * Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_route_being_prepared_keeps_the_local_engine_and_the_rest_starts_when_it_is_abandoned()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        preparation.Dispose();
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void Deselecting_the_local_engine_still_releases_it_at_once()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();

        Assert.Equal([EngineName.Local], rig.Released);
        Rest(rig, 30 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void After_an_idle_release_the_next_route_prepares_the_local_engine_again_and_keeps_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Rest(rig, 10 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
        var preparations = rig.Local.PreparationCount;

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(preparations + 1, rig.Local.PreparationCount);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Rest(rig, 30 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void After_an_idle_release_a_voice_sample_uses_the_local_engine_and_the_rest_starts_again_when_it_ends()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        Rest(rig, 10 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);

        var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-2",
        }));
        Assert.True(answer.Accepted, answer.Reason);
        Rest(rig, 30 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
        Assert.IsType<SynthesizeGiven>(rig.OpenStep<SynthesizeGiven>().Given);

        rig.EndSynthesize();
        Rest(rig, 10 * Minute - Second);
        Assert.Equal([EngineName.Local], rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local, EngineName.Local], rig.Released);
    }

    // Moves the clock without capture or render, firing what Directions asked to be woken for. An intent is answered
    // before Directions' after-event judgement runs, so it settles first, before time moves.
    private static void Rest(DirectionsRig rig, TimeSpan span)
    {
        rig.Settle();
        rig.Clock.Advance(span);
        rig.Settle();
    }
}
