using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's empty transcript once Outgoing can translate: one click starts a call, or Outgoing alone without a call
/// app; the headphone test stays beside it with what it needs; and Incoming's unassigned key can be given in place.
/// </summary>
public sealed class SessionStartPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    private static List<string> IntentNames(PageRun page) =>
        [.. page.Posted.Select(message => JsonNode.Parse(message)!).Where(message => (string?)message["type"] == "intent")
            .Select(message => (string)message["name"]! + " " + message["arguments"]!.ToJsonString())];

    [Fact]
    public void With_a_call_app_chosen_but_not_running_Start_translating_starts_Outgoing_alone_without_refusal()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        // Chosen but not running: Incoming cannot start, so the button promises Translating alone and raises no refusal.
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.PageLoaded();
        Assert.Contains("call-app-not-running", app.View["incoming"]!["lacks"]!.AsArray().Select(lack => (string?)lack));

        var page = Run([.. app.Sent.Select(Deliver), Click("start-call")]);
        Assert.Equal("Start translating", page.TextOf("start-call-label"));
        Assert.Equal(["outgoing-mode {\"mode\":\"translating\"}"], IntentNames(page));
        Assert.True(page.IsShown("start-headphone-test"));
        Assert.Equal("Test in headphones", page.TextOf("start-headphone-test-label"));

        foreach (var post in page.Posted.Where(message => (string?)JsonNode.Parse(message)!["type"] == "intent"))
        {
            app.PageSays(post);
        }

        Assert.Equal("translating", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.Null(app.View["incoming"]!["setback"]);
    }

    [Fact]
    public void A_running_call_app_starts_both_directions_from_the_one_click()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        app.Settle();

        var page = Run([.. app.Sent.Select(Deliver), Deliver(app.View.ToJsonString()), Click("start-call")]);
        foreach (var post in page.Posted.Where(message => (string?)JsonNode.Parse(message)!["type"] == "intent"))
        {
            app.PageSays(post);
        }

        app.WaitForView(view => (bool)view["incoming"]!["on"]!);
        Assert.Equal("translating", app.Mode);

        // Once translating, the start leaves the empty transcript.
        var started = Run([.. app.Sent.Select(Deliver)]);
        Assert.True(started.IsHidden("start-call"));
    }

    [Fact]
    public void Without_a_call_app_or_headphones_Start_translating_asks_only_for_Translating_and_the_test_says_what_it_needs()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Empty(app.View["outgoing"]!["translatingLacks"]!.AsArray());

        var page = Run([.. app.Sent.Select(Deliver), Click("start-call")]);
        Assert.Equal("Start translating", page.TextOf("start-call-label"));
        Assert.False(page.IsDisabled("start-call"));
        Assert.Equal(["outgoing-mode {\"mode\":\"translating\"}"], IntentNames(page));
        Assert.True(page.IsShown("start-headphone-test"));
        Assert.True(page.IsDisabled("start-headphone-test"));
        Assert.Equal("Test needs: Headphones not chosen", page.TextOf("start-headphone-test-reason"));

        app.PageSays(page.Posted.Single(message => (string?)JsonNode.Parse(message)!["name"] == "outgoing-mode"));
        Assert.Equal("translating", app.Mode);
    }

    [Fact]
    public void Nothing_offers_to_start_while_Outgoing_cannot_translate()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = Run([.. app.Sent.Select(Deliver)]);
        Assert.True(page.IsHidden("start-call"));
        Assert.True(page.IsShown("start-headphone-test"));
        Assert.True(page.IsDisabled("start-headphone-test"));
        Assert.StartsWith("Test needs: ", page.TextOf("start-headphone-test-reason"));
    }

    [Fact]
    public void Incoming_with_no_key_is_assigned_from_Session_through_the_Hotkeys_row_and_Stop_ends_it()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.Null(HotkeysPage.Latest(app)["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == "incoming")!["words"]);

        var page = Run([.. app.Sent.Select(Deliver), Click("assign-incoming-from-session")]);
        Assert.StartsWith("Incoming has no key · ", page.TextOf("incoming-key-line"));
        Assert.Equal("Assign", page.TextOf("assign-incoming-from-session"));
        Assert.False(page.IsHidden("hotkeys-view"));
        Assert.Equal(["assign-hotkey {\"hotkey\":\"incoming\"}"], IntentNames(page));
        Assert.True(page.IsShown("stop-assigning-incoming-hotkey"));

        var stopped = Run([.. app.Sent.Select(Deliver), Click("assign-incoming-from-session"), Click("stop-assigning-incoming-hotkey")]);
        Assert.Equal(["assign-hotkey {\"hotkey\":\"incoming\"}", "stop-assigning-hotkey {}"], IntentNames(stopped));
    }

    [Fact]
    public void An_assigned_Incoming_key_needs_no_line()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var hotkeys = HotkeysPage.Latest(app);
        hotkeys["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == "incoming")!["words"] = "F12";
        var page = Run([.. app.Sent.Select(Deliver), Deliver(hotkeys.ToJsonString())]);
        Assert.True(page.IsHidden("incoming-key-line"));
        Assert.True(page.IsShown("start-call"));
    }

    [Fact]
    public void Incoming_key_line_stays_out_of_unfinished_setup_and_appears_once_ready_with_a_call_app_chosen()
    {
        using var fresh = new AppRig(withCable: false);
        fresh.PageLoaded();
        var firstRun = Run([.. fresh.Sent.Select(Deliver)]);
        Assert.True(firstRun.IsHidden("incoming-key-line"));

        // Any single unready setup row (here only virtual microphone, then only headphones) still withholds the line.
        fresh.MakeEverythingPresent();
        fresh.MakeHeadphonesPresent();
        fresh.Settle();
        Assert.True(Run([.. fresh.Sent.Select(Deliver)]).IsHidden("incoming-key-line"));

        using var noHeadphones = new AppRig();
        noHeadphones.MakeEverythingPresent();
        Assert.True(noHeadphones.Settings.ChooseCallApp(CallApp).IsSaved);
        noHeadphones.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        noHeadphones.PageLoaded();
        noHeadphones.Settle();
        Assert.True(Run([.. noHeadphones.Sent.Select(Deliver)]).IsHidden("incoming-key-line"));

        // Once every setup row is ready in ready-call-app with Incoming unassigned, the line shows and Assign lands on Incoming's row.
        noHeadphones.MakeHeadphonesPresent();
        noHeadphones.Settle();
        OperateAtCssViewport(1280, 800, [.. noHeadphones.Sent.Select(Deliver)], "", page =>
        {
            Assert.False(page.Evaluate<bool>("document.getElementById('incoming-key-line').hidden"));
            Assert.StartsWith("Incoming has no key · ", page.TextOf("incoming-key-line"), StringComparison.Ordinal);
            page.ClickId("assign-incoming-from-session");
            Assert.False(page.Evaluate<bool>("document.getElementById('hotkeys-view').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('stop-assigning-incoming-hotkey').hidden"));
            Assert.True(page.Evaluate<bool>("(() => { const r = document.querySelector('[data-hotkey-row=\"incoming\"]').getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight; })()"));
            Assert.Contains(page.Intents(), i => (string?)JsonNode.Parse(i)!["name"] == "assign-hotkey" && (string?)JsonNode.Parse(i)!["arguments"]!["hotkey"] == "incoming");
            return true;
        });
    }
}
