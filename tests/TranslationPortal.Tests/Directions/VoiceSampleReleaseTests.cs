using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The stamp entry's "An engine is released only when no utterance stamped with it remains", read for a voice sample: an
/// engine still synthesizing a sample is kept from release as an utterance stamped with it would keep it.
/// </summary>
public sealed class VoiceSampleReleaseTests
{
    [Fact]
    public void An_engine_synthesizing_a_sample_is_released_only_once_that_step_has_ended()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Gemini.SetReady(true);
        rig.Settle();

        var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-2",
        }));
        Assert.True(answer.Accepted, answer.Reason);
        rig.ChooseEngine(EngineName.Gemini);
        rig.Advance(TimeSpan.FromSeconds(2));
        Assert.DoesNotContain(EngineName.Local, rig.Released);

        var sample = rig.OpenStep<SynthesizeGiven>();
        Assert.False(sample.IsAbandoned);
        rig.EndSynthesize();
        rig.Settle();
        Assert.Contains(EngineName.Local, rig.Released);
    }
}
