using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The host's messages, with the check in the page's place over the app's composition (Composition Window): the whole
/// view state whenever it changes and again when the page says it has loaded, intents answered, and Directions never
/// waiting for the window's thread.
/// </summary>
public sealed class WindowHostTests
{
    [Fact]
    public void A_switch_asked_while_something_lacks_is_answered_refused_with_the_reason_and_the_mode_sent_stays_off()
    {
        using var rig = new AppRig(withCable: false);
        rig.PageLoaded();

        var answer = rig.PageAsks("translating");

        Assert.False((bool)answer["accepted"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)answer["reason"]));
        Assert.All(rig.ViewsSent, view => Assert.Equal("off", (string)view["outgoing"]!["mode"]!));
    }

    [Fact]
    public void A_switch_asked_with_everything_present_is_answered_accepted_and_the_new_mode_is_sent()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();

        var answer = rig.PageAsks("pass-through", id: 7);

        Assert.True((bool)answer["accepted"]!);
        Assert.Equal("pass-through", rig.Mode);
    }

    [Fact]
    public void An_intent_the_page_sent_malformed_is_answered_refused()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();

        rig.PageSays("""{"type":"intent","id":3,"name":"outgoing-mode","arguments":{"mode":1}}""");
        rig.PageSays("""{"type":"intent","id":4,"name":"outgoing-mode","arguments":{"mode":"loud"}}""");
        rig.PageSays("""{"type":"intent","id":5,"name":"outgoing-mode","arguments":{"mode":"off","mode":"translating"}}""");
        rig.PageSays("not a message");
        rig.PageSays("""{"type":"loaded","type":"intent"}""");

        var answers = rig.Sent.Where(text => text.Contains("\"answer\"", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, answers.Count);
        Assert.All(answers, text => Assert.Contains("\"accepted\":false", text, StringComparison.Ordinal));
        Assert.Equal("off", rig.Mode);
    }

    [Fact]
    public void A_page_that_says_it_has_loaded_is_sent_the_whole_state_again_with_nothing_else_changed()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var before = rig.Sent;

        rig.PageLoaded();

        // The whole state again: the hotkeys' state, the import's, the view, the recent conversation, and what replay holds
        // (G18: the window shows again what it lost), each as last sent, and nothing else.
        Assert.Equal([before.Last(HotkeysPage.IsHotkeys), before.Last(IsImport), before.Last(IsView), before.Last(IsConversationContext), before.Last(IsReplayState)],
            rig.Sent.Skip(before.Count));
    }

    [Fact]
    public void A_page_that_starts_listening_after_the_first_state_was_sent_shows_it_once_it_says_it_has_loaded()
    {
        using var rig = new AppRig(pageConnected: false);
        Assert.Empty(rig.Sent);

        rig.ConnectPage();
        rig.PageLoaded();

        Assert.Equal("off", rig.Mode);
    }

    [Fact]
    public void A_page_that_loads_before_the_parts_start_is_sent_the_first_state_once_there_is_one()
    {
        using var rig = new AppRig(beforeStart: rig => rig.Host.Receive("""{"type":"loaded"}"""));

        Assert.Equal("off", rig.Mode);
        Assert.Equal("local", (string)rig.View["engine"]!["name"]!);
    }

    [Fact]
    public async Task With_the_windows_thread_held_directions_goes_on_handling_keys_and_intents()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        var sentBefore = rig.Sent.Count;

        IntentAnswer answer;
        using (rig.WindowThread.Hold())
        {
            rig.Directions.HandKey(HotkeyAction.PassThrough, KeyMotion.Press, rig.Clock.Now);
            var asked = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off));

            // Each times out, failing the check, if Directions waited for the window's thread.
            await rig.Directions.Drained().WaitAsync(EventWait.Limit);
            answer = await asked.WaitAsync(EventWait.Limit);
            Assert.Equal(sentBefore, rig.Sent.Count);
        }

        rig.Settle();
        Assert.True(answer.Accepted);
        Assert.Equal("off", rig.Mode);
        Assert.Contains(rig.ViewsSent, view => (string)view["outgoing"]!["mode"]! == "pass-through");
    }

    [Fact]
    public void The_view_names_the_engine_selected_and_whether_it_is_local_or_cloud()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        Assert.Equal("local", (string)rig.View["engine"]!["name"]!);
        Assert.True((bool)rig.View["engine"]!["isLocal"]!);

        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();

        Assert.Equal("gemini", (string)rig.View["engine"]!["name"]!);
        Assert.Equal("Gemini", (string)rig.View["engine"]!["label"]!);
        Assert.False((bool)rig.View["engine"]!["isLocal"]!);
    }

    private static bool IsImport(string text) => (string?)JsonNode.Parse(text)!["type"] == SettingsImportMessages.ImportType;

    private static bool IsView(string text) => (string?)JsonNode.Parse(text)!["type"] == WindowMessages.ViewType;

    private static bool IsConversationContext(string text) =>
        (string?)JsonNode.Parse(text)!["type"] == ConversationContextMessages.ContextType;

    private static bool IsReplayState(string text) => (string?)JsonNode.Parse(text)!["type"] == ReplayMessages.StateType;
}
