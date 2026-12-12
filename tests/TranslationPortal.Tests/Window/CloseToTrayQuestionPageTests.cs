using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The page's side of the first-close-to-tray notice: fits at 1280×800 and 800×580 in both themes, focuses the hide
/// answer first with all three answers reachable by Tab and pointer, leaves the view behind it inert, names every live
/// activity using <c>mode-words.js</c>'s header wording, updates live with mode changes while open, and discards numeric
/// drafts (G25, G26, G29, G32).
/// </summary>
public sealed class CloseToTrayQuestionPageTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    public void The_question_fits_both_sizes_and_themes_focuses_hide_cycles_all_three_answers_by_Tab_and_blocks_underneath(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        var question = AskCloseToTray(app);

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(question)], FitInspection, page =>
        {
            Assert.True(page.Evaluate<bool>("tpCloseToTrayFit.check()"));
            Assert.Equal("close-to-tray-hide", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Tab reaches every answer in cycle and never leaves the dialog.
            page.Key("Tab", 9);
            Assert.Equal("close-to-tray-stay", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 9);
            Assert.Equal("close-to-tray-quit", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 9);
            Assert.Equal("close-to-tray-hide", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 9, shift: true);
            Assert.Equal("close-to-tray-quit", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Real pointer press over the rail or header underneath takes no effect.
            var rail = page.Evaluate<double[]>("(() => { const b = document.getElementById('nav-general').getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2]; })()");
            page.Move(rail[0], rail[1]);
            page.Press(rail[0], rail[1]);
            page.Release(rail[0], rail[1]);
            Assert.Empty(page.Intents());
            Assert.True(page.Evaluate<bool>("document.getElementById('general-view').hidden"));

            // Escape cancels, closes the dialog, and leaves the window open.
            page.Key("Escape", 27);
            Assert.True(page.Evaluate<bool>("document.getElementById('close-to-tray-scrim').hidden"));
            var cancel = Assert.Single(page.Intents());
            Assert.Equal(("1", "cancel"), ParseAnswer(cancel));
            return true;
        });
    }

    [Theory]
    [InlineData("close-to-tray-hide", "hide", true)]
    [InlineData("close-to-tray-stay", "cancel", true)]
    [InlineData("close-to-tray-quit", "quit", false)]
    public void Each_of_the_three_answers_responds_to_a_real_pointer_press(string buttonId, string expectedAnswer, bool hidesDialog)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        app.PageLoaded();
        var question = AskCloseToTray(app);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(question)], "", page =>
        {
            page.ClickId(buttonId);
            var posted = Assert.Single(page.Intents());
            Assert.Equal(("1", expectedAnswer), ParseAnswer(posted));
            Assert.Equal(hidesDialog, page.Evaluate<bool>("document.getElementById('close-to-tray-scrim').hidden"));
            if (!hidesDialog)
            {
                // While Off sounds play, all three buttons stay disabled and Escape does nothing.
                Assert.True(page.Evaluate<bool>("document.getElementById('close-to-tray-hide').disabled && document.getElementById('close-to-tray-quit').disabled && document.getElementById('close-to-tray-stay').disabled"));
                page.Key("Escape", 27);
                Assert.Single(page.Intents());
            }

            return true;
        });
    }

    [Fact]
    public void Every_live_state_uses_mode_words_header_wording_and_idle_claims_nothing()
    {
        // 1. Nothing live (idle).
        AssertLiveLine(
            setup: _ => { },
            expectedLine: "",
            expectedHeaderEffect: "call hears nothing");

        // 2. Outgoing translating, original volume silent.
        AssertLiveLine(
            setup: app => Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!),
            expectedLine: "Still running: Outgoing is translating (call hears the translation).",
            expectedHeaderEffect: "call hears the translation");

        // 3. Outgoing translating with original volume above silent (G26).
        AssertLiveLine(
            setup: app =>
            {
                Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
            },
            expectedLine: "Still running: Outgoing is translating (call also hears your own voice).",
            expectedHeaderEffect: "call also hears your own voice");

        // 4. Outgoing pass-through.
        AssertLiveLine(
            setup: app => Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!),
            expectedLine: "Still running: Outgoing is in pass-through (call hears your own voice).",
            expectedHeaderEffect: "call hears your own voice");

        // 5. Incoming on alone.
        AssertLiveLine(
            setup: app => Assert.True((bool)app.PageAsksIncoming("on", 10)["accepted"]!),
            expectedLine: "Still running: Incoming is on.",
            expectedHeaderEffect: "call hears nothing");

        // 6. Listening active alone (G25: starts after a first direction switch, then Outgoing returns to off).
        AssertLiveLine(
            setup: app =>
            {
                Assert.True(app.Settings.SetListening(true).IsSaved);
                Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
                Assert.True((bool)app.PageAsks("off", 11)["accepted"]!);
                app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
            },
            expectedLine: "Still running: Listening is on.",
            expectedHeaderEffect: "call hears nothing");

        // 7. Headphone test on (G29).
        AssertLiveLine(
            setup: app =>
            {
                Assert.True((bool)app.PageAsks(10, Intent.StartHeadphoneTestName)["accepted"]!);
                app.WaitForView(view => (bool?)view["headphoneTest"]?["active"] == true);
            },
            expectedLine: "Still running: headphone test · only you hear.",
            expectedHeaderEffect: "headphone test · only you hear");

        // 8. Combined: translating with own voice + Incoming on.
        AssertLiveLine(
            setup: app =>
            {
                Assert.True(app.Settings.SetOutgoingOriginalVolume(0.4).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
                Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
            },
            expectedLine: "Still running: Outgoing is translating (call also hears your own voice) and Incoming is on.",
            expectedHeaderEffect: "call also hears your own voice");
    }

    [Fact]
    public void Mode_changes_while_the_question_stands_update_its_words_with_the_view()
    {
        using var app = new AppRig();
        PrepareAll(app);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        var question = AskCloseToTray(app);
        var beforeChanges = app.Sent.Count;

        OperateAtCssViewport(800, 580, [.. app.Sent.Take(beforeChanges).Select(Deliver), Deliver(question)], "", page =>
        {
            Assert.Equal("Still running: Outgoing is translating (call hears the translation).", page.TextOf("close-to-tray-live"));
            var hideTopInitial = page.Evaluate<double>("document.getElementById('close-to-tray-hide').getBoundingClientRect().top");

            // Hotkey/tray switches to pass-through while the dialog stands.
            var mark = app.Sent.Count;
            Assert.True(app.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
            app.Settle();
            foreach (var msg in app.Sent.Skip(mark)) page.Deliver(msg);
            Assert.Equal("Still running: Outgoing is in pass-through (call hears your own voice).", page.TextOf("close-to-tray-live"));
            Assert.Equal(hideTopInitial, page.Evaluate<double>("document.getElementById('close-to-tray-hide').getBoundingClientRect().top"), 1);

            // Hotkey/tray turns Incoming on.
            mark = app.Sent.Count;
            Assert.True(app.Directions.HandIntent(Intent.SwitchIncoming(true)).GetAwaiter().GetResult().Accepted);
            app.Settle();
            foreach (var msg in app.Sent.Skip(mark)) page.Deliver(msg);
            Assert.Equal("Still running: Outgoing is in pass-through (call hears your own voice) and Incoming is on.", page.TextOf("close-to-tray-live"));
            Assert.Equal(hideTopInitial, page.Evaluate<double>("document.getElementById('close-to-tray-hide').getBoundingClientRect().top"), 1);

            // Both turn off: the live line clears and claims nothing without shifting the answer buttons.
            mark = app.Sent.Count;
            Assert.True(app.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off)).GetAwaiter().GetResult().Accepted);
            Assert.True(app.Directions.HandIntent(Intent.SwitchIncoming(false)).GetAwaiter().GetResult().Accepted);
            app.Settle();
            foreach (var msg in app.Sent.Skip(mark)) page.Deliver(msg);
            Assert.Equal("true", page.Evaluate<string>("document.getElementById('close-to-tray-live').getAttribute('aria-hidden')"));
            Assert.Equal("hidden", page.Evaluate<string>("getComputedStyle(document.getElementById('close-to-tray-live')).visibility"));
            Assert.Equal("", page.TextOf("close-to-tray-live"));
            Assert.Equal(hideTopInitial, page.Evaluate<double>("document.getElementById('close-to-tray-hide').getBoundingClientRect().top"), 1);
            return true;
        });
    }

    [Fact]
    public void At_clamped_large_text_viewport_the_heading_wraps_without_truncation_and_the_body_is_keyboard_scrollable()
    {
        using var app = new AppRig();
        PrepareAll(app);
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.4).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
        var question = AskCloseToTray(app);

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ReduceMotion();
            page.ResizeViewport(213, 333);
            page.Deliver(question);
            Assert.True(page.Evaluate<bool>("(() => { const h = document.getElementById('close-to-tray-title'); return h.scrollWidth <= h.clientWidth + 1; })()"),
                "The dialog heading was truncated at 213×333.");
            Assert.Equal("0", page.Evaluate<string>("document.getElementById('close-to-tray-body').getAttribute('tabindex')"));
            // Tab from initial focus (hide) moves to the scrollable body so PageDown scrolls it.
            page.Key("Tab", 9);
            Assert.Equal("close-to-tray-body", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("PageDown", 34);
            var scrolled = page.Evaluate<double>("new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(document.getElementById('close-to-tray-body').scrollTop))))");
            Assert.True(scrolled > 0, "PageDown did not scroll the overflowing dialog body.");
            return true;
        });
    }

    [Fact]
    public void Opening_discards_a_numeric_draft_and_tray_quit_or_refused_quit_returns_the_page()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        app.PageLoaded();
        var beforeQuestion = app.Sent.Count;
        var question = AskCloseToTray(app);
        var beforeDismiss = app.Sent.Count;
        app.WindowThread.Run(app.Host.QuitFromTray);
        app.Settle();
        var dismissal = app.Sent.Skip(beforeDismiss)
            .Single(text => (string?)JsonNode.Parse(text)!["type"] == CloseToTrayIntents.QuestionType);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Take(beforeQuestion).Select(Deliver)], "", page =>
        {
            // Type an unfinished draft on Outgoing, verify it is present, then open the first-close question: draft is discarded unsaved.
            page.ClickId("nav-outgoing");
            page.ClickId("open-mic-pause");
            page.Key("a", 65, control: true);
            page.Key("Backspace", 8);
            page.TypeText("2.5");
            Assert.Equal("open-mic-pause", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.Equal("2.5", page.Evaluate<string>("document.getElementById('open-mic-pause').value"));

            page.Deliver(question);

            Assert.Equal("0.8", page.Evaluate<string>("document.getElementById('open-mic-pause').value"));
            Assert.DoesNotContain(page.Intents(), text => (string?)JsonNode.Parse(text)?["name"] == "set-open-mic-pause");

            // Dismissal from tray Quit takes the question off the page with no answer sent.
            page.Deliver(dismissal);
            Assert.True(page.Evaluate<bool>("document.getElementById('close-to-tray-scrim').hidden"));
            Assert.Empty(page.Intents());

            // A refused quit answer gives the page back without raising a stray #note banner.
            page.Deliver(question);
            page.ClickId("close-to-tray-quit");
            var quitIntentId = (long)JsonNode.Parse(Assert.Single(page.Intents()))!["id"]!;
            page.Deliver(new JsonObject
            {
                ["type"] = WindowMessages.AnswerType,
                ["id"] = quitIntentId,
                ["accepted"] = false,
                ["reason"] = "That question is no longer open.",
            }.ToJsonString());
            Assert.True(page.Evaluate<bool>("document.getElementById('close-to-tray-scrim').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('note').hidden"));
            return true;
        });
    }

    [Fact]
    public void Escape_leaves_a_panel_dialog_beneath_the_question_open()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        app.PageLoaded();
        var question = AskCloseToTray(app);

        var run = RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), Click("nav-profiles"), Click("delete-profile-0"), Deliver(question),
            PressKey("close-to-tray-hide", "Escape"),
        ]);

        Assert.False(run.IsShown("close-to-tray-question"));
        Assert.True(run.IsShown("profile-delete"));
    }

    private static void AssertLiveLine(Action<AppRig> setup, string expectedLine, string expectedHeaderEffect)
    {
        using var app = new AppRig();
        PrepareAll(app);
        app.PageLoaded();
        setup(app);
        var question = AskCloseToTray(app);

        var run = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(question)]);

        Assert.True(run.IsShown("close-to-tray-question"));
        Assert.Equal("· " + expectedHeaderEffect, run.TextOf("outgoing-now"));
        Assert.Equal(expectedLine == "", run.Dom.Contains("id=\"close-to-tray-live\" aria-hidden=\"true\"", StringComparison.Ordinal));
        Assert.Equal(expectedLine, run.TextOf("close-to-tray-live"));
    }

    private static void PrepareAll(AppRig app)
    {
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        app.Settle();
    }

    private static string AskCloseToTray(AppRig app)
    {
        var before = app.Sent.Count;
        app.WindowThread.Run(() => Assert.True(app.Host.HoldCloseToTray()));
        app.Settle();
        return app.Sent.Skip(before).Single(text => (string?)JsonNode.Parse(text)!["type"] == CloseToTrayIntents.QuestionType);
    }

    private static (string Request, string Answer) ParseAnswer(string json)
    {
        var parsed = JsonNode.Parse(json)!.AsObject();
        Assert.Equal(CloseToTrayIntents.AnswerName, (string?)parsed["name"]);
        return ((string)parsed["arguments"]!["request"]!, (string)parsed["arguments"]!["answer"]!);
    }

    private const string FitInspection = """
        window.tpCloseToTrayFit = {
          check() {
            const byId = id => document.getElementById(id);
            const dialog = byId('close-to-tray-question');
            const box = dialog.getBoundingClientRect();
            if (box.left < 0 || box.top < 0 || box.right > innerWidth || box.bottom > innerHeight) {
              throw new Error('Dialog overflows viewport: ' + JSON.stringify(box));
            }
            if (dialog.scrollWidth > dialog.clientWidth + 1 || dialog.scrollHeight > dialog.clientHeight + 1) {
              throw new Error('Dialog has internal overflow');
            }
            for (const id of ['close-to-tray-title', 'close-to-tray-live', 'close-to-tray-detail', 'close-to-tray-stay', 'close-to-tray-quit', 'close-to-tray-hide']) {
              const el = byId(id);
              const rect = el.getBoundingClientRect();
              const hit = document.elementFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2);
              if (!hit || !el.contains(hit)) throw new Error('#' + id + ' is covered');
            }
            if (!window.standInTextVisible(byId('close-to-tray-title'))) {
              throw new Error('Title is clipped');
            }
            if (!document.querySelector('.window').inert) {
              throw new Error('Window behind dialog is not inert');
            }
            return true;
          },
        };
        """;
}
