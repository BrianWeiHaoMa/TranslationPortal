using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's start button promises "Start call · Translating + Incoming" only when Incoming can actually start (G21),
/// and otherwise reads "Start translating" and starts Translating alone with no Incoming refusal and no warning sound
/// (G30), whether Incoming lacks a running call app, headphones, or a call app that did not start TranslationPortal.
/// </summary>
public sealed class SessionStartHonestLabelPageTests
{
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void Start_button_promises_Incoming_only_when_Incoming_can_start_and_otherwise_starts_Translating_without_refusal_or_warning()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        var process = app.Edge.AddProcess(100, 0, 300, Discord.Path, Discord.ProductName, Discord.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            List<string> PostedIntentsSince(int before) =>
                [.. page.Intents().Skip(before).Select(i => (string)JsonNode.Parse(i)!["name"]!)];

            // 1. Call app exits: button switches to "Start translating", sends only outgoing-mode, plays translating cue (no warning), no refusal banner.
            app.Edge.RemoveProcess(process);
            app.Settle();
            Assert.Contains("call-app-not-running", app.View["incoming"]!["lacks"]!.AsArray().Select(l => (string?)l));
            page.Deliver(app.View.ToJsonString());

            Assert.Equal("Start translating", page.TextOf("start-call-label"));
            var beforeExitClick = page.Intents().Length;
            var cueStart = headphones.Handed.Length;
            page.ClickId("start-call");
            Assert.Equal(["outgoing-mode"], PostedIntentsSince(beforeExitClick));
            app.PageSays(page.Intents().Last());
            app.Settle();
            app.Advance(TimeSpan.FromMilliseconds(500));
            page.Deliver(app.View.ToJsonString());

            Assert.Equal("translating", app.Mode);
            Assert.False((bool)app.View["incoming"]!["on"]!);
            Assert.Null(app.View["incoming"]!["setback"]);
            Assert.True(page.Evaluate<bool>("document.getElementById('incoming-refusal').hidden"));
            HeardCues.AssertCue(ProductSound.EnteredTranslating, headphones.Handed[cueStart..], tolerance: 1e-4f);

            // 2. Return to Off, restart Discord, then unplug headphones: Translating can start, Incoming lacks headphones -> "Start translating", silent (G30), no refusal.
            Assert.True((bool)app.PageAsks("off", 901)["accepted"]!);
            process = app.Edge.AddProcess(101, 0, 310, Discord.Path, Discord.ProductName, Discord.CompanyName,
                format: new AudioFormat(CapturedBlock.SampleRate, 1));
            headphones.Remove();
            app.Settle();
            Assert.Empty(app.View["outgoing"]!["translatingLacks"]!.AsArray());
            Assert.Contains("headphones", app.View["incoming"]!["lacks"]!.AsArray().Select(l => (string?)l));
            page.Deliver(app.View.ToJsonString());

            Assert.Equal("Start translating", page.TextOf("start-call-label"));
            var beforeUnpluggedClick = page.Intents().Length;
            var unpluggedSoundStart = headphones.Handed.Length;
            page.ClickId("start-call");
            Assert.Equal(["outgoing-mode"], PostedIntentsSince(beforeUnpluggedClick));
            app.PageSays(page.Intents().Last());
            app.Settle();
            app.Advance(TimeSpan.FromMilliseconds(500));
            page.Deliver(app.View.ToJsonString());

            Assert.Equal("translating", app.Mode);
            Assert.False((bool)app.View["incoming"]!["on"]!);
            Assert.Null(app.View["incoming"]!["setback"]);
            Assert.True(page.Evaluate<bool>("document.getElementById('incoming-refusal').hidden"));
            Assert.Empty(HeardCues.TrimSilence(headphones.Handed[unpluggedSoundStart..]));

            // 3. Return to Off, plug headphones back in, and simulate Discord having started TranslationPortal -> "Start translating", no refusal, no warning.
            Assert.True((bool)app.PageAsks("off", 902)["accepted"]!);
            headphones.Return();
            app.Edge.RemoveProcess(process);
            var ancestor = app.Edge.AddProcess(50, 0, 50, Discord.Path, Discord.ProductName, Discord.CompanyName,
                format: new AudioFormat(CapturedBlock.SampleRate, 1));
            app.Edge.SetSelfProcess(pid: 1, parentPid: 50, createdAtTicks: 100);
            app.Settle();
            Assert.Contains("call-app-started-translation-portal", app.View["incoming"]!["lacks"]!.AsArray().Select(l => (string?)l));
            page.Deliver(app.View.ToJsonString());

            Assert.Equal("Start translating", page.TextOf("start-call-label"));
            var beforeAncestorClick = page.Intents().Length;
            cueStart = headphones.Handed.Length;
            page.ClickId("start-call");
            Assert.Equal(["outgoing-mode"], PostedIntentsSince(beforeAncestorClick));
            app.PageSays(page.Intents().Last());
            app.Settle();
            app.Advance(TimeSpan.FromMilliseconds(500));
            Assert.Equal("translating", app.Mode);
            Assert.Null(app.View["incoming"]!["setback"]);
            HeardCues.AssertCue(ProductSound.EnteredTranslating, headphones.Handed[cueStart..], tolerance: 1e-4f);

            // 4. Return to Off and restore normal Discord running: label returns to "Start call · Translating + Incoming" and one press starts both.
            Assert.True((bool)app.PageAsks("off", 903)["accepted"]!);
            app.Edge.SetSelfProcess(pid: 1, parentPid: 0, createdAtTicks: 100);
            app.Edge.RemoveProcess(ancestor);
            app.Edge.AddProcess(102, 0, 320, Discord.Path, Discord.ProductName, Discord.CompanyName,
                format: new AudioFormat(CapturedBlock.SampleRate, 1));
            app.Settle();
            Assert.Empty(app.View["incoming"]!["lacks"]!.AsArray());
            page.Deliver(app.View.ToJsonString());

            Assert.Equal("Start call · Translating + Incoming", page.TextOf("start-call-label"));
            var beforeBothClick = page.Intents().Length;
            page.ClickId("start-call");
            Assert.Equal(["outgoing-mode", "incoming-mode"], PostedIntentsSince(beforeBothClick));
            foreach (var post in page.Intents().Skip(beforeBothClick))
            {
                app.PageSays(post);
            }
            app.WaitForView(view => (bool)view["incoming"]!["on"]!);
            Assert.Equal("translating", app.Mode);
            Assert.True((bool)app.View["incoming"]!["on"]!);
            Assert.Null(app.View["incoming"]!["setback"]);
            return true;
        });
    }
}
