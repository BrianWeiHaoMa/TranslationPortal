using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's Translation context operated with real pointer and keys over the running composition: what the next
/// translations are given and where they go, each remembered utterance with its stamped languages, Forget removing one
/// utterance and never its transcript entry, and the transcript docked uncovered while it is open (G1, G2, G3, G16, G17,
/// G18, G24).
/// </summary>
public sealed class ConversationContextInspectorPageTests
{
    private const string Open = "conversation-context-open";

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Forget_by_pointer_and_keys_removes_one_utterance_keeps_the_transcript_and_moves_focus(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        Voice(app, "一つ目", "First");
        Voice(app, "二つ目", "Second");
        // The first two leave the transcript and stay remembered (G18, G24).
        Assert.True((bool)app.PageAsks(901, Intent.ClearTranscriptName)["accepted"]!);
        Voice(app, "三つ目", "Third");

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(Open);
            Assert.False(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.Equal("conversation-context-title", page.Evaluate<string>("document.activeElement.id"));
            AssertTranscriptDockedUncovered(page);
            Assert.Equal([1, 2, 3], Rows(page));
            Assert.Equal("You · Japanese → English", page.Evaluate<string>("document.querySelector('[data-number=\"2\"] .context-turn-meta').textContent"));
            AssertFits(page);

            // The middle one, whose transcript entry was cleared, by pointer: focus goes to the next row's Forget.
            page.ClickId("context-forget-2");
            Relay(app, page, 0);
            Assert.Equal([1, 3], Rows(page));
            Assert.Equal("context-forget-3", page.Evaluate<string>("document.activeElement.id"));
            Assert.Contains("transcript entry stays", page.Evaluate<string>("document.querySelector('.context-feedback').textContent"), StringComparison.Ordinal);

            // The last one, still in the transcript, by keys: its entry stays and focus goes to the remaining row.
            page.KeyWithText("Enter", 0x0D, "\r");
            Relay(app, page, 1);
            Assert.Equal([1], Rows(page));
            Assert.Equal("context-forget-1", page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal("Third", page.TextOf("entry-3-translated"));
            Assert.Empty(app.WithdrawnSent);

            page.Key("Escape", 0x1B);
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.Equal(Open, page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal("view-content", page.Evaluate<string>("document.getElementById('session-view').parentElement.className.split(' ')[0]"));
            return 0;
        });

        // The next translation is given only what was not forgotten, and no older turn comes back (G24).
        app.Hold();
        app.Steps.EndRecognize("四つ目");
        var given = app.Steps.EndTranslate("Fourth");
        Assert.Equal([new ConversationTurn(Direction.Outgoing, "一つ目", "First")], given.Conversation);
    }

    [Fact]
    public void An_empty_memory_shows_the_profile_alone_and_Close_returns_focus_to_the_card()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(Open);
            Assert.Equal("No remembered utterances.", Text(page, ".context-empty"));
            Assert.False(page.Evaluate<bool>("document.querySelector('.context-empty').hidden"));
            Assert.Equal("Both directions", Text(page, ".context-profile h3"));
            page.ClickId("conversation-context-close");
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.Equal(Open, page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(533, 387)]
    public void Speech_voiced_while_the_inspector_is_open_is_visible_when_acknowledged(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        var before = app.Sent.Count;
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人いる");
        app.Steps.EndTranslate("Two enemies on the right, watch out");
        app.Steps.EndSynthesize();
        var run = RunAtCssViewport(width, height,
            [.. app.Sent.Take(before).Select(Deliver), Click(Open), .. app.Sent.Skip(before).Select(Deliver)]);
        var post = run.AcknowledgmentIndex(1, (int)app.Entry(1)["revision"]!);
        Assert.True(run.TranslationVisibleWhenPosted[post]);
        Assert.Contains("conversation-context", run.VisibleIds);
    }

    [Fact]
    public void Split_profiles_same_language_and_a_preparing_engine_are_told_as_they_govern()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var view = app.View;
        var profiles = view["profiles"]!.AsObject();
        var items = profiles["items"]!.AsArray();
        var first = items[0]!.AsObject();
        var incoming = (JsonObject)first.DeepClone();
        incoming["id"] = "incoming-profile";
        incoming["name"] = "Echo";
        incoming["userLanguage"] = "en";
        incoming["callLanguage"] = "en";
        items.Add(incoming);
        profiles["incomingId"] = "incoming-profile";
        first["context"] = "";
        var engine = view["engine"]!.AsObject();
        var effective = (string)engine["name"]!;
        var other = view["engines"]!.AsArray().Select(each => each!.AsObject()).First(each => (string?)each["name"] != effective);
        engine["savedName"] = (string)other["name"]!;
        var context = ConversationContextMessages.Context(new ConversationContext(7,
            [new RetainedConversationTurn(4, Language.English, Language.Japanese, new ConversationTurn(Direction.Incoming, "Where did she go?", null))]));
        var updated = ConversationContextMessages.Context(new ConversationContext(8,
            [new RetainedConversationTurn(4, Language.English, Language.Japanese, new ConversationTurn(Direction.Incoming, "Where did she go?", "どこに行った？"))]));

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString()), Deliver(context)], "", page =>
        {
            page.ClickId(Open);
            var engineWords = Text(page, ".context-engine");
            Assert.Contains((string)engine["label"]!, engineWords, StringComparison.Ordinal);
            Assert.Contains((string)other["label"]! + " takes over once its preparation ends", engineWords, StringComparison.Ordinal);
            Assert.Equal(["Outgoing", "Incoming"], page.Evaluate<string[]>("Array.from(document.querySelectorAll('.context-profile h3'), (each) => each.textContent)"));
            Assert.Equal("No profile context.", Text(page, ".context-profile:first-child .context-note"));
            Assert.Equal("No translation for this direction: speech is shown, not voiced.", Text(page, ".context-profile:last-child .context-note"));
            Assert.Equal("Recognized only", Text(page, "[data-number=\"4\"] .is-translated"));
            page.ClickId("context-forget-4");
            page.Key("Tab", 0x09, shift: true);
            var focused = page.Evaluate<string>("document.activeElement.id");
            page.Deliver(updated);
            Assert.Equal("どこに行った？", Text(page, "[data-number=\"4\"] .is-translated"));
            Assert.Equal("Call · English → Japanese", Text(page, "[data-number=\"4\"] .context-turn-meta"));
            Assert.Equal(focused, page.Evaluate<string>("document.activeElement.id"));

            // Focus the user moved after pressing Forget stays where they put it when the utterance leaves.
            page.Evaluate<bool>("(document.getElementById('conversation-context-close').focus(), true)");
            page.Deliver(ConversationContextMessages.Context(new ConversationContext(9, [])));
            Assert.Equal("conversation-context-close", page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    [Fact]
    public void A_selection_that_empties_memory_sends_the_empty_context_before_the_view_that_names_it()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        Voice(app, "一つ目", "First");
        Assert.True(app.Settings.CreateProfile("Second", Language.English, Language.Japanese, "").IsSaved);
        app.Settle();
        var second = app.Settings.Current.Profiles.Single(profile => profile.Name == "Second").Id;
        var before = app.Sent.Count;
        Assert.True(app.Settings.SelectProfile(second).IsSaved);
        app.Settle();
        var after = app.Sent.Skip(before).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var emptied = after.FindIndex(message => (string?)message["type"] == ConversationContextMessages.ContextType && message["items"]!.AsArray().Count == 0);
        var named = after.FindIndex(message => (string?)message["type"] == "view" && (string?)message["profiles"]!["selectedId"] == second);
        Assert.True(emptied >= 0 && named > emptied, $"empty context at {emptied}, view at {named}");
    }

    private static void Voice(AppRig app, string recognized, string translated)
    {
        app.Hold();
        app.Steps.EndRecognize(recognized);
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
    }

    private static int[] Rows(PointerSession page) =>
        page.Evaluate<int[]>("Array.from(document.querySelectorAll('#conversation-context .context-turn'), (row) => Number(row.dataset.number))");

    private static string Text(PointerSession page, string selector) =>
        page.Evaluate<string>($"document.querySelector('#conversation-context {selector}').textContent");

    // The transcript stands in the dock beside or below the dialog, never under it, and never inert (G18).
    private static void AssertTranscriptDockedUncovered(PointerSession page) => Assert.True(page.Evaluate<bool>("""
        (() => {
          const pane = document.getElementById('session-view');
          if (pane.parentElement.id !== 'live-transcript-dock' || pane.closest('[inert]')) return false;
          const one = pane.getBoundingClientRect();
          const two = document.getElementById('conversation-context').getBoundingClientRect();
          return one.height > 0 && (one.right <= two.left || one.left >= two.right || one.top >= two.bottom || one.bottom <= two.top);
        })()
        """));

    // Nothing in the dialog spills sideways, and its title, Close, and every Forget can be reached.
    private static void AssertFits(PointerSession page) => Assert.True(page.Evaluate<bool>("""
        (() => {
          const dialog = document.getElementById('conversation-context');
          const box = dialog.getBoundingClientRect();
          if (dialog.scrollWidth > dialog.clientWidth + 1 || box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5) return false;
          const body = dialog.querySelector('.dialog-body');
          if (body.scrollWidth > body.clientWidth + 1) return false;
          const close = document.getElementById('conversation-context-close').getBoundingClientRect();
          return close.height > 0 && close.bottom <= box.bottom + 0.5;
        })()
        """));

    // Hands the page's new intents to the host and the host's new messages to the page; returns the intents relayed so far.
    private static int Relay(AppRig app, PointerSession page, int relayed)
    {
        var intents = page.Intents();
        var sentBefore = app.Sent.Count;
        foreach (var intent in intents.Skip(relayed))
        {
            app.PageSays(intent);
        }

        app.Settle();
        foreach (var message in app.Sent.Skip(sentBefore).ToArray())
        {
            page.Deliver(message);
        }

        return intents.Length;
    }
}
