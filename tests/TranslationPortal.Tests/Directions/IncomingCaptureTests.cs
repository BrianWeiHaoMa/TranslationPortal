using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Call-app level normalization before speech detection (Composition Directions), capture lifecycle (G14, G14/G25),
/// and retired-stream block discarding.
/// </summary>
public sealed class IncomingCaptureTests
{
    private const int Rate = CapturedBlock.SampleRate;

    [Fact]
    public void Quiet_call_app_speech_at_minus_35_dbfs_is_normalized_detected_and_recognized_while_silence_produces_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(250).IsSaved);
        rig.Settle();

        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.View.Incoming.On);
        Assert.Single(rig.Edge.OpenedProcessLoopbacks);

        // Pure silence and a -75 dBFS floor must never be amplified into false speech.
        var floor = Signals.Tone(400, 0.00018, Ms(600), Rate);
        app.LoopbackEndpoint!.Feed([.. new float[Rate / 2], .. floor]);
        rig.Advance(Ms(1200));
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Given<RecognizeGiven>());

        // Scale vowel speech down to -35 dBFS RMS (~0.0178).
        var quiet = ScaleToRms(SpeechSamples.Vowels(12_288), 0.0178f);
        app.LoopbackEndpoint!.Feed([.. quiet, .. new float[8_000]]);
        rig.Advance(Ms(1500));

        var recognized = rig.EndRecognize("quiet call speech");
        Assert.Equal(Language.English, recognized.Language);
        Assert.NotEmpty(recognized.Samples);
        // Normalization brings -35 dBFS (~0.0178 RMS) speech up to the standard level before speech detection.
        Assert.True(Rms(recognized.Samples) >= 0.08, $"Expected normalized RMS >= 0.08, got {Rms(recognized.Samples):F4}.");
        Assert.Single(rig.Entries.Select(e => e.Number).Distinct());
        Assert.Equal(Direction.Incoming, rig.Entry(1).Direction);
        Assert.Equal("quiet call speech", rig.Entry(1).RecognizedText);
    }

    [Fact]
    public void Call_app_capture_opens_only_while_incoming_is_on_and_discards_retired_stream_blocks()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        // While incoming is off, no loopback stream is opened.
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
        rig.Advance(Ms(300));
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);

        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.Single(rig.Edge.OpenedProcessLoopbacks);

        // Turn incoming off: loopback closes (no running capture stream) and later advances produce no utterances.
        Assert.True(rig.SwitchIncoming(false).Accepted);
        Assert.False(rig.View.Incoming.On);
        Assert.Throws<InvalidOperationException>(() => app.LoopbackEndpoint!.Feed(SpeechSamples.Vowels(12_288)));
        rig.Advance(Ms(1000));
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Given<RecognizeGiven>());

        // Turn incoming back on: a fresh capture stream opens and detects new speech cleanly.
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.Equal(2, rig.Edge.OpenedProcessLoopbacks.Count);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal(Language.English, rig.EndRecognize("fresh stream").Language);
    }

    private static double Rms(float[] samples)
    {
        double sum = 0;
        foreach (var sample in samples)
        {
            sum += (double)sample * sample;
        }

        return Math.Sqrt(sum / samples.Length);
    }

    private static float[] ScaleToRms(float[] samples, float targetRms)
    {
        var scale = (float)(targetRms / Rms(samples));
        return samples.Select(sample => sample * scale).ToArray();
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
