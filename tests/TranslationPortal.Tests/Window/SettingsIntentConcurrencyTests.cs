using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

public sealed class SettingsIntentConcurrencyTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_held_device_save_neither_delays_a_raw_mode_switch_nor_leaves_the_microphone_open_after_release()
    {
        using var rig = new AppRig();
        var mic = rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Edge.AddHeadphones("new-headphones", "New headphones");
        rig.PageLoaded();
        using var entered = new ManualResetEventSlim();
        using var releaseSave = new ManualResetEventSlim();
        using var subscription = rig.Settings.Subscribe(document =>
        {
            if (document.Headphones?.Id == "new-headphones")
            {
                entered.Set();
                releaseSave.Wait();
            }
        });

        try
        {
            rig.WindowThread.Post(() => rig.Host.Receive("""
                {"type":"intent","id":31,"name":"choose-headphones","arguments":{"endpointId":"new-headphones"}}
                """));
            Assert.True(entered.Wait(WaitLimit), "The page's intent never reached the real Settings save.");
            Assert.DoesNotContain(Answers(rig), answer => (long)answer["id"]! == 31);

            rig.Keyboard.Down(KeyboardKey.F9);
            rig.Keyboard.Up(KeyboardKey.F9);
            await rig.Directions.Drained().WaitAsync(WaitLimit);
            rig.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
            Assert.Equal("translating", rig.Mode);

            rig.Keyboard.Down(KeyboardKey.F8);
            await rig.Directions.Drained().WaitAsync(WaitLimit);
            mic.Sound = _ => 0.25f;
            rig.Advance(TimeSpan.FromMilliseconds(200));
            Assert.Contains(rig.ClipFrames(), sample => sample == 0.125f);

            rig.Keyboard.Up(KeyboardKey.F8);
            await rig.Directions.Drained().WaitAsync(WaitLimit);
            var atRelease = rig.Cable!.HandedToEveryStream.Length;
            mic.Sound = _ => 0.75f;
            rig.Advance(TimeSpan.FromMilliseconds(200));
            var afterRelease = rig.Cable!.HandedToEveryStream[atRelease..];
            Assert.NotEmpty(afterRelease);
            Assert.All(afterRelease, sample => Assert.True(sample is 0f or 0.125f));
            Assert.All(afterRelease.Skip(afterRelease.Length / 2), sample => Assert.Equal(0f, sample));
            Assert.DoesNotContain(Answers(rig), answer => (long)answer["id"]! == 31);
        }
        finally
        {
            releaseSave.Set();
        }

        Assert.True(SpinWait.SpinUntil(() => Answers(rig).Any(answer => (long)answer["id"]! == 31), WaitLimit));
    }

    [Fact]
    public void A_queued_request_checks_the_current_listing_and_a_recovered_page_does_not_receive_an_old_answer()
    {
        using var rig = new AppRig();
        var headphones = rig.Edge.AddHeadphones();
        var microphone = rig.Edge.AddMicrophone("about-to-go", "Temporary microphone");
        rig.PageLoaded();
        using var entered = new ManualResetEventSlim();
        using var releaseSave = new ManualResetEventSlim();
        using var subscription = rig.Settings.Subscribe(document =>
        {
            if (document.Headphones?.Id == headphones.Endpoint.Id)
            {
                entered.Set();
                releaseSave.Wait();
            }
        });

        try
        {
            rig.WindowThread.Post(() => rig.Host.Receive($$$"""
                {"type":"intent","id":1,"name":"choose-headphones","arguments":{"endpointId":"{{{headphones.Endpoint.Id}}}"}}
                """));
            Assert.True(entered.Wait(WaitLimit), "The first device intent never reached the Settings save.");
            rig.PageFails();
            rig.PageLoaded();
            rig.WindowThread.Run(() => rig.Host.Receive("""
                {"type":"intent","id":1,"name":"choose-microphone","arguments":{"endpointId":"about-to-go"}}
                """));
            microphone.Remove();
        }
        finally
        {
            releaseSave.Set();
        }

        Assert.True(SpinWait.SpinUntil(() => Answers(rig).Any(), WaitLimit), "The recovered page got no answer.");
        var answer = Assert.Single(Answers(rig));
        Assert.Equal(1, (long)answer["id"]!);
        Assert.False((bool)answer["accepted"]!);
        Assert.Null(rig.Settings.Current.Microphone);
        Assert.Equal(headphones.Endpoint.Id, rig.Settings.Current.Headphones?.Id);
    }

    private static IEnumerable<JsonObject> Answers(AppRig rig) =>
        rig.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == "answer");
}
