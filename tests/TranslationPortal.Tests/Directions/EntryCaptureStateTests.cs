using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// An outgoing entry says whether its sound is still being captured, which only Directions knows (R1): from the press
/// to the release for a push-to-talk hold or a test's, then no longer, so the window never guesses it from the key.
/// </summary>
public sealed class EntryCaptureStateTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hold_entry_is_capturing_until_the_release_and_then_awaits_recognition(bool test)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        if (test)
        {
            var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
            Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
            rig.Settle();
            Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);
        Assert.True(rig.Entry(1).Capturing);
        Assert.Equal(test, rig.Entry(1).IsTest);

        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.05 * Second);

        var released = rig.Entry(1);
        Assert.False(released.Capturing);
        Assert.Null(released.Outcome);
        Assert.Null(released.RecognizedText);
    }

    [Fact]
    public void A_cancelled_hold_entry_is_no_longer_capturing()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);

        rig.Cancel();

        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        // Its capturing entry leaves the transcript rather than being revised.
        Assert.Equal([1], rig.Withdrawn);
        Assert.Single(rig.Entries);
    }
}
