using TranslationPortal.Audio;

namespace TranslationPortal.Tests.Support;

/// <summary>Which product sound reached the headphones, told apart by the cue Audio itself plays for each.</summary>
internal static class HeardCues
{
    private static readonly TimeSpan Observation = TimeSpan.FromSeconds(1);

    internal static void AssertCue(ProductSound sound, float[] samples, float tolerance = 0f)
    {
        var expected = TrimSilence(ReferenceCue(sound), tolerance);
        var heard = TrimSilence(samples, tolerance);
        Assert.True(heard.Length > 0, $"No {sound} cue reached the headphones.");
        Assert.True(heard.Length == expected.Length && heard.Zip(expected).All(pair => Math.Abs(pair.First - pair.Second) <= tolerance),
            $"The headphones did not receive exactly the {sound} cue.");
    }

    // The existing Audio operation identifies the cue's samples independently of how the app chooses a sound.
    internal static float[] ReferenceCue(ProductSound sound)
    {
        var rig = new AudioRig(withCable: false);
        try
        {
            var headphones = rig.ChooseHeadphones();
            Assert.True(rig.Router.PlaySound(sound, gain: 1));
            rig.Edge.Advance(Observation);
            var samples = headphones.Handed;
            Assert.True(Signals.FirstAbove(samples, 0.1f) >= 0, $"The {sound} reference cue is too quiet.");
            return TrimSilence(samples);
        }
        finally
        {
            rig.Router.Shutdown();
        }
    }

    internal static float[] TrimSilence(float[] samples, float threshold = 0f)
    {
        var first = Signals.FirstAbove(samples, threshold);
        var last = Signals.LastAbove(samples, threshold);
        return first < 0 ? [] : samples[first..(last + 1)];
    }
}
