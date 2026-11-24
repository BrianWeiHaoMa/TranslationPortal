using System.Text.Json.Nodes;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

public sealed class MicrophoneLevelDeliveryTests
{
    [Fact]
    public async Task A_busy_window_does_not_delay_a_release_and_gets_only_the_latest_pending_level()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageAsks("translating");
        rig.PageShowsMicrophoneChooser(1);
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();

        var before = rig.Sent.Count;
        using (rig.WindowThread.Hold())
        {
            await Task.Run(() =>
            {
                microphone.Sound = _ => 0.25f;
                rig.Edge.Advance(TimeSpan.FromMilliseconds(200));
                rig.Keyboard.Up(KeyboardKey.F8);
                microphone.Sound = _ => 0.5f;
                rig.Edge.Advance(TimeSpan.FromMilliseconds(200));
                microphone.Sound = _ => 0.75f;
                rig.Edge.Advance(TimeSpan.FromMilliseconds(200));
            }).WaitAsync(TimeSpan.FromSeconds(5));
            await rig.Directions.Drained().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Single(rig.Steps.Given<RecognizeGiven>());
            Assert.Equal(before, rig.Sent.Count);
        }

        rig.Settle();
        var delivered = rig.Sent.Skip(before).Select(text => JsonNode.Parse(text)!).ToList();
        var released = delivered.FindIndex(message => (string?)message["type"] == "view");
        var reading = delivered.FindIndex(message => (string?)message["type"] == "microphone-level");
        Assert.True(released >= 0 && reading > released);
        Assert.False((bool)delivered[released]["microphoneMeter"]!["capturing"]!);
        Assert.Equal(0.75f, (float)Assert.Single(rig.MicrophoneLevelsSent)["peak"]!);
    }

    [Fact]
    public void A_pending_peak_from_the_failed_page_is_dropped_before_replaying_the_same_hold()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageAsks("translating");
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();

        using (rig.WindowThread.Hold())
        {
            rig.WindowThread.Post(() => rig.Host.PageFailed(() => rig.Host.Receive("""{"type":"loaded"}""")));
            microphone.Sound = _ => 1f;
            rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        }

        rig.WindowThread.Drain();
        rig.Settle();
        Assert.Equal(2, rig.ViewsSent.Count(view => (bool)view["microphoneMeter"]!["capturing"]!));
        Assert.Empty(rig.MicrophoneLevelsSent);
        microphone.Sound = _ => 0.25f;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(0.25f, (float)rig.MicrophoneLevelsSent[^1]["peak"]!);
    }
}
