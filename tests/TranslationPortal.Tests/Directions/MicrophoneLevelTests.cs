using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class MicrophoneLevelTests
{
    [Fact]
    public void A_delayed_packet_contributes_only_samples_captured_during_the_hold()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        // The press falls in the middle of the second packet. Neither packet has arrived yet.
        rig.Clock.Advance(TimeSpan.FromMilliseconds(15));
        var press = rig.Clock.Now;
        microphone.Sound = at => at < press ? 1f : 0.25f;
        rig.Press(HotkeyAction.PushToTalk);
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Advance(TimeSpan.FromMilliseconds(4));
        Assert.Empty(rig.MicrophoneLevels);

        rig.Advance(TimeSpan.FromMilliseconds(1));
        var current = Assert.Single(rig.MicrophoneLevels);
        Assert.Equal(0.25f, current.Peak);
        Assert.Equal(rig.View.MicrophoneMeter.Revision, current.Revision);

        rig.Release(HotkeyAction.PushToTalk);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Single(rig.MicrophoneLevels);
    }
}
