using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated pointer-and-key checks for re-choosing the current missing headphones (named or Windows default) in
/// Audio's headphone picker to retry immediately (G21, G33).
/// </summary>
public sealed class AudioDevicesRetryPageTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Operating_the_headphone_picker_to_rechoose_missing_headphones_retries_and_recovers_immediately(bool windowsDefault)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.Edge.AddHeadphones("hp-1", "USB Headphones", StandInAudioEdge.Mono48k);
        if (windowsDefault)
        {
            app.Edge.SetDefault(EndpointFlow.Render, headphones, notify: false);
        }

        headphones.RefusesToOpen = true;
        var choice = windowsDefault ? DeviceChoice.WindowsDefault : new DeviceChoice("hp-1", "USB Headphones");
        Assert.True(app.Settings.ChooseHeadphones(choice).IsSaved);
        app.PageLoaded();
        app.Settle();
        Assert.False((bool)app.View["headphones"]!["present"]!);

        OperateAtCssViewport(1080, 720, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-audio-devices");
            Assert.Equal("Missing", page.TextOf("headphones-status"));
            Assert.Equal("", page.Evaluate<string>("document.getElementById('headphones-choice').value"));
            Assert.Contains("not working", page.Evaluate<string>("document.getElementById('headphones-choice').options[0].text"), StringComparison.Ordinal);
            Assert.True(page.Evaluate<bool>("document.getElementById('headphone-test').disabled"));

            // Clear the refusal without advancing Clock or firing EndpointsChanged: re-choosing must retry immediately.
            headphones.RefusesToOpen = false;
            var relayed = page.Intents().Length;

            // Focus the picker by pointer and select the matching option by keyboard:
            // index 0 is the disabled placeholder, index 1 is Windows default, index 2 is USB Headphones.
            page.ClickId("headphones-choice");
            page.Key("ArrowDown", 40);
            if (!windowsDefault)
            {
                page.Key("ArrowDown", 40);
            }

            page.Key("Enter", 13);

            var after = page.Relay(app, relayed);
            Assert.True(after > relayed, "Re-choosing the current missing headphones posted no choose-headphones intent.");
            Assert.True((bool)app.View["headphones"]!["present"]!);
            Assert.True(headphones.Stream!.IsRunning);
            Assert.Equal("Connected", page.TextOf("headphones-status"));
            Assert.Equal(windowsDefault ? "windows-default" : "hp-1", page.Evaluate<string>("document.getElementById('headphones-choice').value"));
            Assert.False(page.Evaluate<bool>("document.getElementById('headphone-test').disabled"));
            return true;
        });
    }
}
