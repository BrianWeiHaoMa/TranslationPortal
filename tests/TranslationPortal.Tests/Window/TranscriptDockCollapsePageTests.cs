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
/// The transcript fills from the top while short and still follows and holds once it overflows (G18); docked, its head
/// rests on one row at 1280 × 800 with Minimize at its top right; and the docked transcript, on every view but Session
/// and under a profile dialog over Session, collapses to a 34 px bar below 1100 px or a 36 px strip from there and comes
/// back, by real pointer and keys, keeping its state across views for the document. Collapsed, every entry is still
/// acknowledged as it arrives, so live speech is voiced (G18); the bar counts distinct new entries, leaves out replayed
/// and withdrawn ones, marks a failure with a red count without opening itself (G19), offers Cancel speech while a cancel
/// would act (G12), and a restore shows what arrived past any earlier hold. Through the page's files in headless Edge.
/// </summary>
public sealed class TranscriptDockCollapsePageTests
{
    private static readonly string[] DockedViews = ["profiles", "engines", "audio-devices", "outgoing", "incoming", "hotkeys", "voices", "general"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_short_transcript_fills_from_the_top_and_a_long_one_still_follows_and_holds(bool dock)
    {
        RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            .. Enumerable.Range(1, 2).Select(number => Deliver(WindowMessages.Entry(Voiced(number)))),
            Inspect(new { topFilled = true }),
            .. Enumerable.Range(3, 16).Select(number => Deliver(WindowMessages.Entry(Voiced(number)))),
            Inspect(new { atBottom = true }),
            Inspect(new { scrollUp = true }),
            Deliver(WindowMessages.Entry(Voiced(19))),
            Inspect(new { held = "↓ 1 new" }),
        ], Inspection);
    }

    // In a call: translating, at rest and while a cancel would act. In Off the headphone test's switch takes the heading's
    // row and the controls the row under it, by design (transcript.css).
    [Fact]
    public void The_docked_head_rests_on_one_row_at_1280_by_800_with_minimize_at_its_top_right()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        var canCancel = JsonNode.Parse(app.View.ToJsonString())!.AsObject();
        canCancel["outgoing"]!["cancelCanAct"] = true;
        var page = RunAtCssViewport(1280, 800, [
            .. app.Sent.Select(Deliver),
            Deliver(WindowMessages.Entry(Voiced(1))),
            Click("nav-engines"),
            Inspect(new { oneRow = true }),
            Deliver(canCancel.ToJsonString()),
            Inspect(new { oneRow = true }),
        ], Inspection);
        Assert.False(page.IsDisabled("cancel"));
        Assert.True(page.IsShown("dock-minimize"));
        Assert.False(page.IsShown("dock-minimized"));
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    [InlineData(853, 533, ThemeChoice.Dark)]
    public void Every_docked_view_and_a_dialog_over_Session_collapse_and_restore_by_pointer_and_keys_keeping_the_state_across_views(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();
        var strip = width >= 1100;

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(WindowMessages.Entry(Voiced(1)))], Probes, page =>
        {
            page.ClickId("nav-" + DockedViews[0]);
            var open = page.Evaluate<double[]>("tpDock.contentSize()");
            Assert.True(page.Evaluate<bool>("tpDock.visible('dock-minimize')"), "Minimize is not offered on " + DockedViews[0]);
            page.ClickId("dock-minimize");
            AssertCollapsed(page, strip, DockedViews[0]);
            var closed = page.Evaluate<double[]>("tpDock.contentSize()");
            Assert.True(strip ? closed[0] >= open[0] + 200 : closed[1] >= open[1] + 40, $"The view did not take the dock's room: {string.Join(',', open)} → {string.Join(',', closed)}");
            page.ClickId("dock-restore");
            Assert.Equal("dock-minimize", page.Evaluate<string>("document.activeElement.id"));
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertCollapsed(page, strip, DockedViews[0]);
            TabTo(page, "dock-restore");
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.True(page.Evaluate<bool>("tpDock.visible('session-view')"), "Enter on a Tab-reached Restore did not bring the dock back");
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertCollapsed(page, strip, DockedViews[0]);

            foreach (var (view, index) in DockedViews.Select((view, index) => (view, index)).Skip(1))
            {
                page.ClickId("nav-" + view);
                AssertCollapsed(page, strip, view);
                if (strip && view == "engines")
                {
                    Assert.True(page.Evaluate<bool>("tpDock.wholeText('local-title') && document.querySelector('.view-content').getBoundingClientRect().width > 720"),
                        "Engines does not have its two-column room with the strip");
                }

                // Restored by keyboard on even views and by pointer on odd ones, then put away again the other way.
                if (index % 2 == 0)
                {
                    TabTo(page, "dock-restore");
                    page.KeyWithText("Enter", 0x0D, "\r");
                }
                else
                {
                    page.ClickId("dock-restore");
                }

                Assert.Equal("dock-minimize", page.Evaluate<string>("document.activeElement.id"));
                Assert.True(page.Evaluate<bool>("tpDock.visible('session-view') && !tpDock.visible('dock-minimized')"), "The dock did not come back on " + view);
                if (index % 2 == 0)
                {
                    page.KeyWithText("Enter", 0x0D, "\r");
                }
                else
                {
                    page.ClickId("dock-minimize");
                }

                AssertCollapsed(page, strip, view);
            }

            // Session laid out has no Minimize; a profile dialog over it docks the transcript, still put away.
            page.ClickId("nav-session");
            Assert.True(page.Evaluate<bool>("tpDock.visible('session-view') && !tpDock.visible('dock-minimize') && !tpDock.visible('dock-minimized')"));
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            AssertCollapsed(page, strip, "the profile dialog");
            Assert.True(page.Evaluate<bool>("tpDock.dialogActionsShown()"), "The profile dialog's actions are not in view above the bar");
            page.ClickId("dock-restore");
            Assert.True(page.Evaluate<bool>("tpDock.visible('session-view') && tpDock.visible('dock-minimize')"), "The dock did not come back under the dialog");
            return true;
        });
    }

    [Fact]
    public void A_fresh_page_starts_with_the_dock_open()
    {
        var page = RunAtCssViewport(800, 580, [
            .. ReadySession(),
            Deliver(WindowMessages.Entry(Voiced(1))),
            Click("nav-hotkeys"),
        ]);
        Assert.True(page.IsShown("session-view"));
        Assert.True(page.IsHidden("dock-minimized"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Collapsed_it_acknowledges_at_once_counts_new_entries_marks_failures_red_and_a_restore_shows_them_past_a_hold(int width, int height)
    {
        var failure = new StepFailure(FailureCause.ProviderUnreachable, "Gemini could not be reached.");
        var page = RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Voiced(number)))),
            Click("nav-engines"),
            Inspect(new { scrollUp = true }),
            Click("dock-minimize"),
            // One entry in two revisions, one replayed, one failed, one withdrawn: two new, one failed.
            Deliver(WindowMessages.Entry(Voiced(17) with { Revision = 1, Outcome = null, TranslatedText = null })),
            Deliver(WindowMessages.Entry(Voiced(17) with { Revision = 2, Outcome = null })),
            Deliver(WindowMessages.Entry(Voiced(18), replayed: true)),
            Deliver(WindowMessages.Entry(Voiced(19) with { Outcome = UtteranceOutcome.Failed, TranslatedText = null, Failure = failure })),
            Deliver(WindowMessages.Entry(Voiced(20) with { Outcome = null })),
            Deliver(TranscriptWithdrawalMessages.Withdrawn(20)),
            Inspect(new { counts = new { unseen = "2", failed = "1", cause = width < 1100 ? failure.Sentence : "" } }),
            Deliver(WindowMessages.Entry(Voiced(21))),
            Click("dock-restore"),
            Inspect(new { restored = 19 }),
            // Put away again: Session laid out shows what arrived, so the bar counts nothing on the next view.
            Click("dock-minimize"),
            Deliver(WindowMessages.Entry(Voiced(22))),
            Inspect(new { counts = new { unseen = "1", failed = "", cause = "" } }),
            Click("nav-session"),
            Click("nav-engines"),
            Inspect(new { counts = new { unseen = "", failed = "", cause = "" } }),
        ], Inspection);

        foreach (var (number, revision) in new[] { (17, 1), (17, 2), (18, 4), (19, 4), (20, 4), (21, 4), (22, 4) })
        {
            page.AcknowledgmentIndex(number, revision);
        }

        Assert.False(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(17, 2)], "A collapsed dock still showed the entry.");
        Assert.True(page.IsShown("dock-minimized"));
    }

    [Fact]
    public void Cancel_speech_sits_beside_restore_on_the_bar_and_hands_focus_to_restore_when_a_cancel_can_no_longer_act()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        var canCancel = JsonNode.Parse(app.View.ToJsonString())!.AsObject();
        canCancel["outgoing"]!["cancelCanAct"] = true;
        var cannot = JsonNode.Parse(app.View.ToJsonString())!.AsObject();
        cannot["outgoing"]!["cancelCanAct"] = false;

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Deliver(canCancel.ToJsonString()), Deliver(WindowMessages.Entry(Voiced(1)))], Probes, page =>
        {
            page.ClickId("nav-outgoing");
            page.ClickId("dock-minimize");
            Assert.True(page.Evaluate<bool>("tpDock.visible('dock-min-cancel') && !document.getElementById('dock-restore').querySelector('button')"
                + " && document.getElementById('dock-min-cancel').parentElement.id === 'dock-minimized'"));
            Assert.True(page.Evaluate<bool>("tpDock.barFits()"), "The bar's contents overflow it");
            page.ClickId("dock-min-cancel");
            Assert.Equal("cancel", (string?)JsonNode.Parse(page.Intents()[^1])!["name"]);
            Assert.Equal("dock-min-cancel", page.Evaluate<string>("document.activeElement.id"));
            page.Deliver(cannot.ToJsonString());
            Assert.False(page.Evaluate<bool>("tpDock.visible('dock-min-cancel')"));
            Assert.Equal("dock-restore", page.Evaluate<string>("document.activeElement.id"));
            return true;
        });
    }

    [Fact]
    public void When_the_collapsed_dock_goes_a_keyboard_user_on_it_lands_on_the_views_rail_item()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        var translating = app.Sent.Count;
        Assert.True((bool)app.PageAsks("off", id: 901)["accepted"]!);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Take(translating).Select(Deliver)], Probes, page =>
        {
            page.ClickId("nav-engines");
            page.ClickId("dock-minimize");
            Assert.Equal("dock-restore", page.Evaluate<string>("document.activeElement.id"));
            page.Deliver(app.View.ToJsonString());
            Assert.False(page.Evaluate<bool>("tpDock.visible('live-transcript-dock')"), "The dock stayed without entries or live states");
            Assert.Equal("nav-engines", page.Evaluate<string>("document.activeElement.id"));
            return true;
        });
    }

    [Fact]
    public void An_arriving_entry_closes_a_menu_lying_over_the_collapsed_strip()
    {
        var page = RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            Deliver(WindowMessages.Entry(Voiced(1))),
            Click("nav-engines"),
            Click("dock-minimize"),
            Click("profile-chip"),
            Inspect(new { menuOverStrip = true }),
            Deliver(WindowMessages.Entry(Voiced(2) with { Outcome = UtteranceOutcome.Failed, TranslatedText = null, Failure = new StepFailure(FailureCause.EngineError, "The engine stopped with an error.") })),
            Inspect(new { counts = new { unseen = "1", failed = "1", cause = "" } }),
        ], Inspection);
        Assert.Equal("false", Attribute(page, "profile-chip", "aria-expanded"));
    }

    [Fact]
    public void A_restore_shows_a_failure_taller_than_the_list_from_its_start()
    {
        var tall = string.Join(" ", Enumerable.Repeat("右に敵が二人いる、気をつけて。", 60));
        RunAtCssViewport(800, 580, [
            .. ReadySession(),
            .. Enumerable.Range(1, 4).Select(number => Deliver(WindowMessages.Entry(Voiced(number)))),
            Click("nav-engines"),
            Click("dock-minimize"),
            Deliver(WindowMessages.Entry(Voiced(5) with { RecognizedText = tall, Outcome = UtteranceOutcome.Failed, TranslatedText = null, Failure = new StepFailure(FailureCause.EngineError, "The engine stopped with an error.") })),
            Click("dock-restore"),
            Inspect(new { statusShown = 5 }),
        ], Inspection);
    }

    [Fact]
    public void A_live_utterance_is_voiced_while_the_dock_is_collapsed_and_the_bar_counts_it()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        var delivered = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            page.ClickId("nav-voices");
            page.ClickId("dock-minimize");
            var acknowledged = 0;
            void Exchange()
            {
                foreach (var message in app.Sent.Skip(delivered).ToList())
                {
                    page.Deliver(message);
                }

                delivered = app.Sent.Count;
                var acknowledgments = page.Evaluate<string[]>("window.standInPosted").Where(each => (string?)JsonNode.Parse(each)!["type"] == "acknowledged").ToList();
                foreach (var each in acknowledgments.Skip(acknowledged))
                {
                    app.PageSays(each);
                }

                acknowledged = acknowledgments.Count;
            }

            app.Hold();
            app.Steps.EndRecognize("右に敵が二人");
            Exchange();
            app.Steps.EndTranslate("Two enemies on the right.");
            Exchange();
            app.Steps.EndSynthesize();
            app.Advance(TimeSpan.FromSeconds(2));
            Exchange();
            app.Advance(TimeSpan.FromSeconds(2));
            Exchange();
            Assert.NotEmpty(app.ClipFrames());
            Assert.True(page.Evaluate<bool>("tpDock.visible('dock-minimized') && !tpDock.visible('session-view')"), "The dock opened itself");
            Assert.Equal("1", page.TextOf("dock-unseen").Split(' ')[0]);
            return true;
        });
    }

    // Real Tab presses from wherever focus stands until it reaches the control: the control is in the Tab order.
    private static void TabTo(PointerSession page, string id)
    {
        for (var press = 0; press < 120 && page.Evaluate<string>("document.activeElement.id") != id; press++)
        {
            page.Key("Tab", 0x09);
        }

        Assert.Equal(id, page.Evaluate<string>("document.activeElement.id"));
    }

    private static void AssertCollapsed(PointerSession page, bool strip, string where)
    {
        Assert.True(page.Evaluate<bool>("tpDock.visible('dock-minimized') && !tpDock.visible('session-view')"), "The dock is not collapsed on " + where);
        var size = page.Evaluate<double[]>("tpDock.dockSize()");
        Assert.True(strip ? Math.Abs(size[0] - 36) < 0.6 : Math.Abs(size[1] - 34) < 0.6, $"The collapsed dock on {where} measures {size[0]} × {size[1]}");
        Assert.True(page.Evaluate<bool>("tpDock.barFits()"), "The bar's contents overflow it on " + where);
        Assert.True(page.Evaluate<bool>("document.querySelector('main').scrollWidth <= document.querySelector('main').clientWidth"), "The page overflows sideways on " + where);
        Assert.Equal(0, page.Evaluate<int>("[...document.getElementById('session-view').querySelectorAll('button, [tabindex]')].filter(each => each.checkVisibility()).length"));
    }

    private const string Probes = """
        window.tpDock = {
          visible: (id) => { const each = document.getElementById(id); return Boolean(each && each.checkVisibility({ visibilityProperty: true })); },
          dockSize: () => { const box = document.getElementById('live-transcript-dock').getBoundingClientRect(); return [box.width, box.height]; },
          contentSize: () => { const box = document.querySelector('.view-content').getBoundingClientRect(); return [box.width, box.height]; },
          wholeText: (id) => { const each = document.getElementById(id); return each.scrollWidth <= each.clientWidth + 0.5; },
          barFits: () => {
            const bar = document.getElementById('dock-minimized').getBoundingClientRect();
            return [...document.querySelectorAll('#dock-minimized > *, #dock-restore > *')].filter((each) => each.checkVisibility()).every((each) => {
              const box = each.getBoundingClientRect();
              return box.left >= bar.left - 0.5 && box.right <= bar.right + 0.5 && box.top >= bar.top - 0.5 && box.bottom <= bar.bottom + 0.5;
            });
          },
          dialogActionsShown: () => {
            const actions = document.querySelector('.scrim:not([hidden]) .dialog-actions, .scrim:not([hidden]) .actions');
            const dock = document.getElementById('live-transcript-dock').getBoundingClientRect();
            if (!actions) return false;
            const box = actions.getBoundingClientRect();
            return box.height > 0 && (dock.top >= box.bottom - 0.5 || dock.left >= box.right - 0.5);
          },
        };
        """;

    private const string Inspection = """
        function fail(message) { throw new Error(message); }
        function surface(token) {
          const probe = document.createElement('div');
          probe.style.background = 'var(' + token + ')';
          document.body.append(probe);
          const colour = getComputedStyle(probe).backgroundColor;
          probe.remove();
          return colour;
        }
        function inspectPage(step) {
          const list = document.getElementById('transcript');
          if (step.topFilled) {
            const head = document.querySelector('#session-view .pane-head').getBoundingClientRect();
            const first = list.firstElementChild.getBoundingClientRect();
            const top = list.getBoundingClientRect().top;
            if (Math.abs(first.top - top) > 1 || Math.abs(top - head.bottom) > 1.5) fail('The first entry is ' + (first.top - head.bottom) + ' px below the head');
          }
          if (step.atBottom) {
            if (list.scrollHeight <= list.clientHeight) fail('The list does not overflow');
            if (Math.abs(list.scrollTop + list.clientHeight - list.scrollHeight) > 1) fail('The list is not at its newest entry');
          }
          if (step.scrollUp) {
            list.scrollTop = 0;
            list.dispatchEvent(new Event('scroll'));
          }
          if (step.held) {
            if (document.getElementById('transcript-pinned').hidden) fail('No strip under the held list');
            if (document.getElementById('transcript-jump').textContent !== step.held) fail('The strip says ' + document.getElementById('transcript-jump').textContent);
            if (list.scrollTop !== 0) fail('The held list moved to ' + list.scrollTop);
          }
          if (step.oneRow) {
            const head = document.querySelector('.live-transcript-dock .pane-head');
            const heading = head.querySelector('h1').getBoundingClientRect();
            const middle = heading.top + heading.height / 2;
            for (const each of head.querySelectorAll('button')) {
              if (!each.checkVisibility({ visibilityProperty: true })) continue;
              const box = each.getBoundingClientRect();
              if (Math.abs(box.top + box.height / 2 - middle) > 3) fail('#' + each.id + ' is not on the heading\'s row: ' + [...head.children].map((child) => child.tagName + '#' + child.id + ' ' + JSON.stringify(child.getBoundingClientRect())).join('; '));
            }
            const own = head.getBoundingClientRect();
            const minimize = document.getElementById('dock-minimize').getBoundingClientRect();
            if (own.height > 34) fail('The head is ' + own.height + ' px tall');
            if (Math.abs(own.right - 8 - minimize.right) > 1 || minimize.top - own.top > 4) fail('Minimize is not at the head\'s top right');
          }
          if (step.counts) {
            const bar = document.getElementById('dock-minimized');
            if (bar.hidden || !document.getElementById('live-transcript-dock').classList.contains('is-collapsed')) fail('The dock opened itself');
            const unseen = document.getElementById('dock-unseen');
            const failed = document.getElementById('dock-failed');
            const cause = document.getElementById('dock-failed-cause');
            const said = (badge) => badge.hidden ? '' : badge.firstChild.textContent;
            if (said(unseen) !== step.counts.unseen) fail('The bar counts ' + said(unseen) + ' new, not ' + step.counts.unseen);
            if (said(failed) !== step.counts.failed) fail('The bar counts ' + said(failed) + ' failed, not ' + step.counts.failed);
            const causeShown = cause.checkVisibility() ? cause.textContent : '';
            if (causeShown !== step.counts.cause) fail('The bar gives the cause "' + causeShown + '"');
            if (getComputedStyle(bar).backgroundColor !== surface('--surface')) fail('The bar is ' + getComputedStyle(bar).backgroundColor);
            if (step.counts.failed && getComputedStyle(failed).backgroundColor !== surface('--red-fill')) fail('The failure count is not red');
            if (step.counts.failed) {
              const box = failed.getBoundingClientRect();
              const own = bar.getBoundingClientRect();
              if (!failed.checkVisibility({ visibilityProperty: true, opacityProperty: true }) || box.width < 1 || box.left < own.left || box.right > own.right || box.top < own.top || box.bottom > own.bottom) fail('The failure count is not seen on the bar');
              if (!failed.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2))) fail('The failure count is covered');
            }
          }
          if (step.menuOverStrip) {
            const menu = document.querySelector('.chip-menu:not([hidden])');
            if (!menu) fail('No menu opened');
            const panel = menu.getBoundingClientRect();
            const bar = document.getElementById('dock-minimized').getBoundingClientRect();
            if (!(panel.right > bar.left && panel.bottom > bar.top)) fail('The menu does not lie over the strip');
          }
          if (step.statusShown) {
            const status = document.querySelector('#entry-' + step.statusShown + ' .entry-status').getBoundingClientRect();
            const view = list.getBoundingClientRect();
            if (list.scrollHeight - list.clientHeight - list.scrollTop < 1) fail('The list stands at the tall failure\'s end');
            if (status.top < view.top - 0.5 || status.bottom > view.bottom + 0.5) fail('The failure\'s status is out of view');
          }
          if (step.restored) {
            if (!document.getElementById('dock-minimized').hidden) fail('The dock did not come back');
            if (!document.getElementById('transcript-pinned').hidden) fail('The earlier hold is still pinned');
            const row = document.getElementById('entry-' + step.restored).getBoundingClientRect();
            const view = list.getBoundingClientRect();
            if (row.top < view.top - 0.5 || row.bottom > view.bottom + 0.5) fail('The latest failure is not in view');
            if (!document.getElementById('dock-unseen').hidden || !document.getElementById('dock-failed').hidden) fail('The counts stayed');
          }
        }
        """;

    private static string Attribute(PageRun page, string id, string name)
    {
        var tag = System.Text.RegularExpressions.Regex.Match(page.Dom, $"<\\w+[^>]*\\bid=\"{id}\"[^>]*>").Value;
        return System.Text.RegularExpressions.Regex.Match(tag, $"\\b{name}=\"([^\"]*)\"").Groups[1].Value;
    }

    private static TranscriptEntry Voiced(int number) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local);

    private static PageStep[] ReadySession()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }
}
