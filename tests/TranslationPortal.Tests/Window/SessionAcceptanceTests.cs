using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The stage's acceptance through the app's own composition on stand-ins, from raw keys at the keyboard edge, with the
/// check in the page's place and the page's files in headless Edge given the host's very messages (product `Done when`
/// 1 short of a person; G1, G6, G7, G8, G11, G18, G20, G21, P1).
/// </summary>
public sealed class SessionAcceptanceTests
{
    private const int CaptureRate = 16_000;
    private const int CableRate = 48_000;
    private const float Clip = -0.25f;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ClipLength = TimeSpan.FromMilliseconds(200);

    [Fact]
    public void From_raw_keys_a_held_sentence_is_voiced_once_the_page_acknowledges_it_and_pass_through_carries_the_microphone()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent(new(CaptureRate, 1));
        var cable = rig.Cable!;
        rig.PageLoaded();

        // Before any key, nothing the microphone picks up reaches the call.
        microphone.Sound = _ => 0.125f;
        rig.Advance(Second);
        Assert.Equal("off", rig.Mode);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));
        microphone.Sound = null;

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        // F8 held across ten seconds of silence between two halves, then sound with the key up.
        float[] held = [.. Signals.Constant(0.125f, Second, CaptureRate), .. new float[10 * CaptureRate], .. Signals.Constant(0.375f, Second, CaptureRate)];
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        microphone.Feed(held);
        rig.Advance(12 * Second);
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        microphone.Feed(Signals.Constant(0.5f, Second, CaptureRate));
        rig.Advance(Second);

        var recognition = Assert.Single(rig.Steps.Given<RecognizeGiven>());
        Assert.Equal(held, recognition.Samples);
        rig.Steps.EndRecognize("右に敵が二人いる、気をつけて");
        rig.Steps.EndTranslate("Two enemies on the right, watch out");
        rig.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(Clip, ClipLength, CableRate), CableRate));
        rig.Advance(Second);
        Assert.Empty(NonSilent(cable.HandedToEveryStream));

        // The page is sent the entry; the check acknowledges the revision carrying the translated text.
        var entry = rig.Entry(1);
        Assert.Equal("Two enemies on the right, watch out", (string?)entry["translated"]);
        rig.Acknowledge(1);
        rig.Advance(Second);
        Assert.Equal(Signals.Constant(Clip, ClipLength, CableRate, 2), TrimSilence(cable.HandedToEveryStream));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);

        // F9 again: pass-through carries the microphone's samples unchanged.
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
        rig.Advance(0.1 * Second);
        var passThroughStart = cable.HandedToEveryStream.Length;
        var remark = Signals.Ramp(CaptureRate / 2);
        microphone.Feed(remark);
        rig.Advance(Second);
        float[] padded = [.. new float[CaptureRate / 10], .. remark, .. new float[CaptureRate / 10]];
        Assert.Equal(TrimSilence(Signals.Stereo(Resampler.ConvertWhole(padded, CaptureRate, CableRate))), TrimSilence(cable.HandedToEveryStream[passThroughStart..]));

        // Once more: the next hold is voiced, and none of its sound is carried.
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        rig.AcknowledgeEachEntry = true;
        var translationStart = cable.HandedToEveryStream.Length;
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        microphone.Feed(Signals.Constant(0.125f, 0.3 * Second, CaptureRate));
        rig.Advance(0.3 * Second);
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(0.1 * Second);
        rig.Steps.EndRecognize("左の建物に入った");
        rig.Steps.EndTranslate("She went into the building on the left");
        rig.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(Clip, ClipLength, CableRate), CableRate));
        rig.Advance(Second);
        Assert.Equal(Signals.Constant(Clip, ClipLength, CableRate, 2), TrimSilence(cable.HandedToEveryStream[translationStart..]));
        Assert.Equal("voiced", (string?)rig.Entry(2)["outcome"]);
    }

    [Fact]
    public void From_a_fresh_start_the_page_shows_off_no_vb_cable_and_the_local_engine_and_after_f9_the_refusal_with_every_lack()
    {
        using var rig = new AppRig(withCable: false);
        rig.PageLoaded();

        var fresh = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal(["off"], fresh.ModesPressed());
        Assert.Equal("Missing", fresh.TextOf("rail-microphone-state"));
        var audio = Run([.. rig.Sent.Select(Deliver), Click("virtual-microphone-rail")]);
        Assert.True(audio.IsShown("audio-devices-view"));
        Assert.Equal("No VB-CABLE was found, so there is no virtual microphone.", audio.TextOf("audio-virtual-mic-missing-says"));
        Assert.Contains("<a href=\"https://vb-audio.com/Cable/\">https://vb-audio.com/Cable/</a>", audio.TextOf("audio-virtual-mic-remedy"), StringComparison.Ordinal);
        Assert.Equal("Local engine", fresh.TextOf("engine-name"));
        Assert.Equal("Local", fresh.TextOf("engine-kind"));
        Assert.True(fresh.IsHidden("refusal"));

        rig.Tap(KeyboardKey.F9);
        var refused = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal(["off"], refused.ModesPressed());
        Assert.False(refused.IsHidden("refusal"));
        Assert.Equal("Translating refused · nothing changed", refused.TextOf("refusal-title"));
        var items = refused.TextOf("refusal-items");
        foreach (var words in new[]
        {
            "No microphone is chosen.", "Choose your microphone in Audio.",
            "No VB-CABLE was found, so there is no virtual microphone.",
            "No profile is selected for the outgoing direction.", "Create a profile, or select one in Profiles.",
            "The local engine is not ready: its models are not downloaded.", "Download the local engine's models in Engines.",
        })
        {
            Assert.Contains(words, items, StringComparison.Ordinal);
        }
    }

    private static float[] NonSilent(float[] samples) => samples.Where(sample => sample != 0).ToArray();

    private static float[] TrimSilence(float[] samples)
    {
        var first = Array.FindIndex(samples, sample => sample != 0);
        var last = Array.FindLastIndex(samples, sample => sample != 0);
        return first < 0 ? [] : samples[first..(last + 1)];
    }
}
