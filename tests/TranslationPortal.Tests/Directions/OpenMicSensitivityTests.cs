using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Open mic sensitivity at the real speech detector (G9): High starts an utterance on quiet speech that Normal misses,
/// Low ignores mid-level sound that Normal takes as speech, in translating and in the headphone test (G29). Each frame is
/// judged at the sensitivity saved when it was captured, a change keeps the detector's running state, and the call app's
/// detection (incoming and listening, G13, G25) stays at Normal whatever the user chose for their own microphone.
/// </summary>
public sealed class OpenMicSensitivityTests
{
    private const int Rate = CapturedBlock.SampleRate;

    // The real detector scores these synthetic vowels, at these gains and lengths, between the stops' onsets: the
    // quiet one from 0.35 to under 0.45, the middle one from 0.5 to under 0.6.
    private static readonly float[] Quiet = Scaled(SpeechSamples.Vowels(Rate * 23 / 10), 0.01f);
    private static readonly float[] Middle = Scaled(SpeechSamples.Vowels(Rate * 24 / 10), 0.015f);

    public static TheoryData<bool, OpenMicSensitivity, bool, bool> Stops()
    {
        TheoryData<bool, OpenMicSensitivity, bool, bool> cases = new();
        foreach (var test in new[] { false, true })
        {
            cases.Add(test, OpenMicSensitivity.High, true, true);
            cases.Add(test, OpenMicSensitivity.Normal, false, true);
            cases.Add(test, OpenMicSensitivity.Low, false, false);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Stops))]
    public void Each_stop_decides_whether_quiet_and_middling_sound_begins_an_utterance(
        bool headphoneTest, OpenMicSensitivity sensitivity, bool hearsQuiet, bool hearsMiddle)
    {
        foreach (var (signal, heard) in new[] { (Quiet, hearsQuiet), (Middle, hearsMiddle) })
        {
            using var rig = new DirectionsRig(withCable: !headphoneTest);
            var microphone = StartOpenMic(rig, sensitivity, headphoneTest);
            microphone.Feed([.. signal, .. new float[Rate / 2]]);
            rig.Advance(Ms(3200));

            Assert.Equal(heard ? 1 : 0, Utterances(rig));
            Assert.All(rig.Entries, entry => Assert.Equal(headphoneTest, entry.IsTest));
        }
    }

    [Fact]
    public void Sound_captured_before_a_change_is_judged_at_the_stop_saved_when_it_was_captured()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig, OpenMicSensitivity.Normal, headphoneTest: false);
        microphone.Feed([.. Quiet, .. new float[Rate / 2]]);
        // The quiet speech is captured before the change but reaches the detector after it.
        rig.Clock.Advance(Ms(2900));
        Assert.True(rig.Settings.SetOpenMicSensitivity(OpenMicSensitivity.High).IsSaved);
        rig.Settle();
        rig.Advance(Ms(300));
        Assert.Equal(0, Utterances(rig));

        // Speech captured after the change is judged at High.
        microphone.Feed([.. Quiet, .. new float[Rate / 2]]);
        rig.Advance(Ms(3200));
        Assert.Equal(1, Utterances(rig));
    }

    [Fact]
    public void A_change_during_speech_keeps_the_detectors_state_so_the_utterance_goes_on_whole()
    {
        using var rig = new DirectionsRig();
        // The shortest pause: a detector starting over would hear its first frames as a pause and cut the speech.
        var microphone = StartOpenMic(rig, OpenMicSensitivity.Normal, headphoneTest: false, pause: SettingsRules.MinOpenMicPauseMilliseconds);
        var speech = Scaled(SpeechSamples.Vowels(3 * Rate), 0.03f);
        microphone.Feed([.. speech, .. new float[Rate / 2]]);
        rig.Advance(Ms(1500));
        Assert.Equal(1, Utterances(rig));

        Assert.True(rig.Settings.SetOpenMicSensitivity(OpenMicSensitivity.High).IsSaved);
        rig.Settle();
        rig.Advance(Ms(2000));

        var recognized = Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(1, Utterances(rig));
        Assert.True(recognized.Samples.Length > 2 * Rate, $"The utterance was cut at {recognized.Samples.Length} samples.");
    }

    // Listening shares this detector (IncomingRoute's call-app intake), so incoming stands for both.
    [Fact]
    public void The_call_apps_speech_is_detected_alike_whatever_the_users_open_mic_sensitivity()
    {
        var heard = new List<(int Entries, int Samples)>();
        foreach (var sensitivity in new[] { OpenMicSensitivity.Low, OpenMicSensitivity.High })
        {
            using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
            var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
            Assert.True(rig.Settings.SetIncomingPauseMilliseconds(250).IsSaved);
            Assert.True(rig.Settings.SetOpenMicSensitivity(sensitivity).IsSaved);
            rig.Settle();
            Assert.True(rig.SwitchIncoming(true).Accepted);
            app.LoopbackEndpoint!.Feed([.. CallAppSound(), .. new float[Rate / 2]]);
            rig.Advance(Ms(5000));
            heard.Add((Utterances(rig), rig.Given<RecognizeGiven>().Sum(given => given.Samples.Length)));
        }

        Assert.True(heard[0].Entries > 0 && heard[0].Samples > 0, "The call app's speech was not heard at all.");
        Assert.Equal(heard[0], heard[1]);
    }

    // Vowels under loud noise: after the call app's level is brought to the standard one, the detector scores it
    // around the stops' onsets, so a stop applied to the call app would change what is heard.
    private static float[] CallAppSound()
    {
        var vowels = SpeechSamples.Vowels(4 * Rate);
        var random = new Random(7);
        return [.. vowels.Select(sample => sample + 0.16f * (float)(random.NextDouble() * 2 - 1))];
    }

    private static StandInEndpoint StartOpenMic(
        DirectionsRig rig, OpenMicSensitivity sensitivity, bool headphoneTest, int pause = 300)
    {
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pause).IsSaved);
        Assert.True(rig.Settings.SetOpenMicSensitivity(sensitivity).IsSaved);
        rig.Settle();
        if (headphoneTest)
        {
            var headphones = rig.Edge.AddHeadphones();
            Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
            rig.Settle();
            Assert.True(rig.Ask(new Intent("start-headphone-test", new Dictionary<string, string>())).Accepted);
            rig.WaitForView(view => view.HeadphoneTest.AwaitingSpeech);
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        return microphone;
    }

    // Entries are listed once per revision.
    private static int Utterances(DirectionsRig rig) => rig.Entries.Select(entry => entry.Number).Distinct().Count();

    private static float[] Scaled(float[] samples, float gain) => [.. samples.Select(sample => sample * gain)];

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
