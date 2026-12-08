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
    public void With_a_call_app_chosen_one_click_asks_for_Translating_and_Incoming_and_each_answers_on_its_own_terms()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        // Chosen but not running: Incoming is refused on its own terms while Outgoing starts.
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.PageLoaded();
        Assert.Contains("call-app-not-running", app.View["incoming"]!["lacks"]!.AsArray().Select(lack => (string?)lack));

        var page = Run([.. app.Sent.Select(Deliver), Click("start-call")]);
        Assert.Equal("Start call · Translating + Incoming", page.TextOf("start-call-label"));
        Assert.Equal(["outgoing-mode {\"mode\":\"translating\"}", "incoming-mode {\"mode\":\"on\"}"], IntentNames(page));
        Assert.True(page.IsShown("start-headphone-test"));
        Assert.Equal("Test in headphones", page.TextOf("start-headphone-test-label"));

        foreach (var post in page.Posted.Where(message => (string?)JsonNode.Parse(message)!["type"] == "intent"))
        {
            app.PageSays(post);
        }

        Assert.Equal("translating", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.NotNull(app.View["incoming"]!["setback"]);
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
}
