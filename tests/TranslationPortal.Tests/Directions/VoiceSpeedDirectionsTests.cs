using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Synthesis is given the voice speed of its direction as saved when its utterance began (G7, G13, One stamp per
/// utterance): the outgoing speed for outgoing utterances and headphone tests (G29), the incoming speed for incoming ones,
/// a change applying from the next utterance; and the normal speed for a voice sample, whatever either direction's.
/// </summary>
public sealed class VoiceSpeedDirectionsTests
{
    [Fact]
    public void An_outgoing_utterance_is_voiced_at_the_speed_stamped_at_its_start_and_a_change_applies_from_the_next()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        Assert.True(rig.Settings.SetIncomingVoiceSpeed(VoiceSpeed.Fastest).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        // A change while the utterance is being captured leaves that utterance's speed as it began.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Faster).IsSaved);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        rig.EndRecognize("first");
        // And a change while it is translated, before it is voiced.
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Normal).IsSaved);
        rig.Settle();
        rig.EndTranslate("first translated");
        Assert.Equal(VoiceSpeed.Slowest, rig.EndSynthesize().Speed);
        rig.Advance(TimeSpan.FromMilliseconds(400));

        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Slower).IsSaved);
        rig.Settle();
        rig.Hold();
        rig.EndRecognize("second");
        rig.EndTranslate("second translated");
        Assert.Equal(
            new SynthesizeGiven("second translated", Language.English, "en-voice-1", "", VoiceSpeed.Slower), rig.EndSynthesize());
    }

    [Fact]
    public void A_headphone_test_is_voiced_at_the_outgoing_speed_stamped_at_its_start()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Fastest).IsSaved);
        Assert.True(rig.Settings.SetIncomingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        rig.Settle();
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Slower).IsSaved);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        rig.EndRecognize("testing");
        rig.EndTranslate("testing translated");
        Assert.Equal(VoiceSpeed.Fastest, rig.EndSynthesize().Speed);
        rig.Advance(TimeSpan.FromMilliseconds(400));
        Assert.True(rig.Entry(1).IsTest);

        rig.Hold();
        rig.EndRecognize("again");
        rig.EndTranslate("again translated");
        Assert.Equal(VoiceSpeed.Slower, rig.EndSynthesize().Speed);
    }

    [Fact]
    public void An_incoming_utterance_is_voiced_at_the_incoming_speed_stamped_at_its_start()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetIncomingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Fastest).IsSaved);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        // A change while an utterance is heard governs only the next one.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True(rig.Settings.SetIncomingVoiceSpeed(VoiceSpeed.Faster).IsSaved);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(1200));
        rig.EndRecognize("first line");
        rig.EndTranslate("第一");
        Assert.Equal(VoiceSpeed.Slowest, rig.EndSynthesize().Speed);
        rig.Advance(TimeSpan.FromMilliseconds(400));

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("second line");
        rig.EndTranslate("第二");
        Assert.Equal(VoiceSpeed.Faster, rig.EndSynthesize().Speed);
    }

    [Fact]
    public void A_voice_sample_is_voiced_at_the_normal_speed_whatever_either_directions_speed()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        Assert.True(rig.Settings.SetIncomingVoiceSpeed(VoiceSpeed.Fastest).IsSaved);
        rig.Settle();

        foreach (var language in new[] { "en", "ja" })
        {
            var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
            {
                ["engine"] = "local",
                ["language"] = language,
                ["voice"] = $"{language}-voice-2",
            }));
            Assert.True(answer.Accepted, answer.Reason);

            var sample = rig.EndSynthesize();
            Assert.Equal($"{language}-voice-2", sample.Voice);
            Assert.Equal(VoiceSpeed.Normal, sample.Speed);
        }
    }
}
