using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's Conversation memory card operated with real pointer and keys over the running composition: the limit saved
/// inline in step with General, a refused save, the 4,000-character budget's explanation, the card's one-row fit, and a
/// refused Clear's dismissal (G23, G24, P7, State: Settings).
/// </summary>
public sealed class SessionConversationMemoryPageTests
{
    private const string Limit = "session-conversation-length";
    private const string GeneralLimit = "recent-conversation-length";

    [Fact]
    public void The_limit_changes_on_Session_through_the_host_General_follows_and_Off_stays_choosable()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var answered = 0;
            Assert.Equal(("8", "8"), (Value(page, Limit), Value(page, GeneralLimit)));
            // Typing a value chooses it; Home chooses the first, Off; arrows step from the newest request, each one saved.
            foreach (var (key, expected, shown) in new[] { ("4", 4, "4"), ("Home", 0, "Off"), ("ArrowDown", 8, "8") })
            {
                page.ClickId(Limit);
                page.Key("Escape", 0x1B);
                if (key == "4")
                {
                    page.KeyWithText(key, 0x34, key);
                }
                else if (key == "Home")
                {
                    page.Key(key, 0x24);
                }
                else
                {
                    for (var step = 0; step < 8; step++)
                    {
                        page.Key(key, 0x28);
                    }
                }

                answered = Relay(app, page, answered);
                Assert.Equal(expected, app.Settings.Current.RecentConversationLength);
                Assert.Equal((expected.ToString(), expected.ToString()), (Value(page, Limit), Value(page, GeneralLimit)));
                Assert.Equal(shown, page.Evaluate<string>($"document.getElementById('{Limit}').selectedOptions[0].text"));
                Assert.False(page.Evaluate<bool>($"document.getElementById('{Limit}').disabled"));
                Assert.Equal(expected == 0, page.Evaluate<bool>("document.getElementById('recent-conversation-count').hidden"));
            }

            return 0;
        });
    }

    [Fact]
    public void A_refused_save_leaves_both_lists_at_the_saved_limit_and_says_so()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetRecentConversationLength(6).IsSaved);
        app.PageLoaded();
        var path = storage.File(SettingsStore.FileName);
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(Limit);
            page.Key("Escape", 0x1B);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                page.KeyWithText("3", 0x33, "3");
                Relay(app, page, 0);
            }

            Assert.Equal(6, app.Settings.Current.RecentConversationLength);
            Assert.Equal(("6", "6"), (Value(page, Limit), Value(page, GeneralLimit)));
            Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
            Assert.False(page.Evaluate<bool>("document.getElementById('save-feedback').hidden"));
            return 0;
        });
    }

    [Fact]
    public void A_turn_over_the_budget_marks_the_count_explains_it_and_Clear_ends_it()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize(new string('長', RecentConversation.MaxTextLength));
        app.Steps.EndTranslate("A very long answer.");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        var memory = app.View["recentConversation"]!;
        Assert.Equal((0, "latest-too-long", true), ((int)memory["count"]!, (string?)memory["capEviction"], (bool)memory["canEmpty"]!));

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            Assert.True(page.Evaluate<bool>("document.getElementById('recent-conversation-count').hidden"));
            Assert.Equal("0 of", page.TextOf("conversation-cap-info"));
            page.ClickId("conversation-cap-info");
            Assert.False(page.Evaluate<bool>("document.getElementById('conversation-cap').hidden"));
            Assert.Contains("over 4,000 characters", page.TextOf("conversation-cap"), StringComparison.Ordinal);
            page.Key("Escape", 0x1B);
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-cap').hidden"));
            Assert.Equal("conversation-cap-info", page.Evaluate<string>("document.activeElement.id"));

            page.ClickId("empty-conversation");
            Relay(app, page, 0);
            Assert.Equal("none", (string?)app.View["recentConversation"]!["capEviction"]);
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-cap-info').hidden"));
            Assert.Equal("0 of", page.TextOf("recent-conversation-count"));
            Assert.False(page.Evaluate<bool>("document.getElementById('recent-conversation-count').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('empty-conversation').disabled"));
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Heading_count_limit_and_Clear_share_one_row_in_the_fullest_card(int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        var states = SessionFitStates.Fullest(rig);
        foreach (var capEviction in new[] { "oldest-dropped", "none" })
        {
            RunAtCssViewport(width, height, [.. states.Shown(), states.Show(view => view["recentConversation"]!["capEviction"] = capEviction),
                RevealNearest("empty-conversation"), NoHorizontalOverflow(), ControlsFit(".recent-row", "button, select"), Inspect(true)], OneRow);
        }
    }

    [Fact]
    public void A_refused_Clear_is_told_on_the_card_with_a_dismiss_named_for_conversation_memory()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var view = app.View;
        view["recentConversation"]!["count"] = 2;
        view["recentConversation"]!["canEmpty"] = true;
        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())], "", page =>
        {
            page.ClickId("empty-conversation");
            var intent = JsonNode.Parse(Assert.Single(page.Intents()))!;
            Assert.Equal(Intent.EmptyConversationName, (string?)intent["name"]);
            page.Deliver(WindowMessages.Answer((long)intent["id"]!, IntentAnswer.No("Conversation memory could not be cleared.")));
            Assert.False(page.Evaluate<bool>("document.getElementById('conversation-feedback').hidden"));
            Assert.Contains("could not be cleared", page.TextOf("conversation-feedback"), StringComparison.Ordinal);
            Assert.Equal("Dismiss conversation memory feedback",
                page.Evaluate<string>("document.querySelector('#conversation-feedback .message-close').getAttribute('aria-label')"));
            return 0;
        });
    }

    private const string OneRow = """
        function inspectPage() {
          const heading = document.querySelector('.recent-row h2');
          const range = document.createRange();
          range.selectNodeContents(heading.querySelector('button') ?? heading); // The heading's words, which open the Translation context.
          if (range.getClientRects().length !== 1) throw new Error('The Conversation memory heading wrapped');
          const cap = document.getElementById('conversation-cap-info');
          const count = cap.hidden ? document.getElementById('recent-conversation-count') : cap;
          const boxes = [heading, count, document.getElementById('session-conversation-length'), document.getElementById('empty-conversation')]
            .map((element) => element.getBoundingClientRect());
          for (let index = 1; index < boxes.length; index++) {
            if (boxes[index].width === 0 || boxes[index - 1].right > boxes[index].left + 0.5) {
              throw new Error('The Conversation memory row is out of order or overlaps at item ' + index);
            }
            if (boxes[index].top >= boxes[0].bottom || boxes[index].bottom <= boxes[0].top) {
              throw new Error('The Conversation memory row is not one row at item ' + index);
            }
          }
          const row = document.querySelector('.recent-row').getBoundingClientRect();
          if (boxes.at(-1).right > row.right + 0.5) throw new Error('Clear passes the end of its row');
        }
        """;

    private static string Value(PointerSession page, string id) =>
        page.Evaluate<string>($"document.getElementById('{id}').value");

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
