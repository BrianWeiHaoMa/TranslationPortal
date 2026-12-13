using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Clear transcript (G18): the transcript head's Clear, on Session and in the dock beside another view, asks first in a
/// popover anchored to it, saying how many finished entries go and that entries in progress and conversation memory stay
/// unless its unticked box is ticked (G24); only its own Clear sends the one clear-transcript intent, and the page removes
/// entries only when the host says which, taking their Copy menus and delay steps out of the body, as it does for a
/// withdrawn entry. Operated by real pointer and keys through the page's files in headless Edge.
/// </summary>
public sealed class TranscriptClearPageTests
{
    [Theory]
    [InlineData(1280, 800, false, false, ThemeChoice.Light)]
    [InlineData(1280, 800, true, true, ThemeChoice.Dark)]
    [InlineData(800, 580, true, false, ThemeChoice.Light)]
    [InlineData(800, 580, true, true, ThemeChoice.Dark)]
    [InlineData(800, 580, false, false, ThemeChoice.Dark)]
    [InlineData(533, 387, true, false, ThemeChoice.Dark)]
    [InlineData(533, 387, true, true, ThemeChoice.Light)]
    [InlineData(533, 387, false, false, ThemeChoice.Light)]
    public void Clear_asks_first_and_only_its_confirmation_sends_one_intent_by_pointer_and_keys(int width, int height, bool dock, bool inCall, ThemeChoice theme)
    {
        // Docked in a call the head rests on one row; in Off the headphone test's switch takes the heading's row.
        OperateAtCssViewport(width, height, [.. ReadySession(theme, memoryCount: 2, inCall), Deliver(Entry(Voiced(1))), Deliver(Entry(Voiced(2))), Deliver(Entry(InProgress(3)))], Probes, page =>
        {
            if (dock)
            {
                page.ClickId("nav-hotkeys");
            }

            Assert.Equal("Clear transcript", page.Evaluate<string>("document.getElementById('clear-transcript').getAttribute('aria-label')"));
            Assert.Equal("Clear conversation memory", page.Evaluate<string>("document.getElementById('empty-conversation').getAttribute('aria-label')"));
            Assert.Equal("", page.Evaluate<string>("tpClear.headFits()"));
            if (inCall)
            {
                Assert.Equal("", page.Evaluate<string>("tpClear.oneRow()"));
            }

            // Escape, from a pointer open: nothing sent, focus back on Clear.
            page.ClickId("clear-transcript");
            AssertAsks(page, "Clear 2 finished entries?", "1 entry still in progress stays.");
            Assert.Equal("clear-transcript-cancel", page.Evaluate<string>("document.activeElement.id"));
            page.Key("Escape", 0x1B);
            Assert.False(page.Evaluate<bool>("tpClear.visible('clear-transcript-confirm')"));
            Assert.Equal("clear-transcript", page.Evaluate<string>("document.activeElement.id"));

            // Enter opens it again with the box unticked; Cancel by pointer sends nothing either.
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertAsks(page, "Clear 2 finished entries?", "1 entry still in progress stays.");
            page.ClickId("clear-transcript-memory");
            Assert.True(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').checked"));
            page.ClickId("clear-transcript-cancel");
            Assert.False(page.Evaluate<bool>("tpClear.visible('clear-transcript-confirm')"));
            Assert.Equal("clear-transcript", page.Evaluate<string>("document.activeElement.id"));
            Assert.Empty(ClearIntents(page));

            // Reopened, the box is unticked again; confirmed as it stands, transcript only.
            page.ClickId("clear-transcript");
            Assert.False(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').checked"));
            page.ClickId("clear-transcript-confirm-button");
            Assert.Equal(["{}"], ClearIntents(page));
            Assert.False(page.Evaluate<bool>("tpClear.visible('clear-transcript-confirm')"));
            Assert.Equal(3, page.Evaluate<int>("document.querySelectorAll('#transcript > .entry').length"));

            // The host says which left: only then do they go, and the one in progress stays with Clear disabled.
            page.Deliver(TranscriptClearMessages.Cleared([1, 2]));
            Assert.Equal([3], page.Evaluate<int[]>("[...document.querySelectorAll('#transcript > .entry')].map((row) => Number(row.dataset.number))"));
            Assert.True(page.Evaluate<bool>("document.getElementById('clear-transcript').disabled"));
            Assert.True(page.Evaluate<bool>("document.activeElement !== document.body && tpClear.visible(document.activeElement.id)"),
                "Focus left on a hidden or disabled control: " + page.Evaluate<string>("document.activeElement.id"));

            // Once it finishes, Clear is offered again; ticked by keyboard, the one intent also empties memory.
            page.Deliver(Entry(Voiced(3) with { Revision = 5 }));
            page.ClickId("clear-transcript");
            AssertAsks(page, "Clear 1 finished entry?", "");
            page.Key("Tab", 0x09);
            Assert.Equal("clear-transcript-confirm-button", page.Evaluate<string>("document.activeElement.id"));
            page.Key("Tab", 0x09, shift: true);
            page.Key("Tab", 0x09, shift: true);
            Assert.Equal("clear-transcript-memory", page.Evaluate<string>("document.activeElement.id"));
            page.KeyWithText(" ", 0x20, " ");
            page.Key("Tab", 0x09);
            page.Key("Tab", 0x09);
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Equal(["{}", """{"emptyConversation":"true"}"""], ClearIntents(page));
            return 0;
        });
    }

    // Memory emptied while the box has focus hands focus to Cancel, the confirmation still open.
    [Fact]
    public void Memory_emptying_leaves_the_open_confirmation_open_with_focus_on_cancel()
    {
        var (steps, view) = Ready(ThemeChoice.Light, memoryCount: 1, inCall: true);
        OperateAtCssViewport(1280, 800, [.. steps, Deliver(Entry(Voiced(1)))], Probes, page =>
        {
            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-memory");
            Assert.Equal("clear-transcript-memory", page.Evaluate<string>("document.activeElement.id"));
            view["recentConversation"]!["count"] = 0;
            view["recentConversation"]!["canEmpty"] = false;
            page.Deliver(view.ToJsonString());
            Assert.True(page.Evaluate<bool>("tpClear.visible('clear-transcript-confirm')"), "The confirmation closed");
            Assert.Equal("clear-transcript-cancel", page.Evaluate<string>("document.activeElement.id"));
            Assert.True(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').disabled"));
            return 0;
        });
    }

    // Hundreds of finished entries leave in one pass: the page answers well inside a second, not after one layout per row.
    [Fact]
    public void A_long_run_clears_at_once_and_focus_on_what_left_lands_on_a_shown_control()
    {
        OperateAtCssViewport(800, 580, [
            .. ReadySession(ThemeChoice.Dark, memoryCount: 0),
            .. Enumerable.Range(1, 500).Select(number => Deliver(Entry(Voiced(number)))),
            Deliver(Entry(InProgress(501) with { TranslatedText = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out.", 40)) })),
        ], Probes, page =>
        {
            page.Evaluate<bool>("(document.getElementById('entry-500-copy').focus(), true)");
            var milliseconds = page.Evaluate<double>("tpClear.timed(" + TranscriptClearMessages.Cleared([.. Enumerable.Range(1, 500)]) + ")");
            Assert.True(milliseconds < 1_000, $"Clearing 500 entries took {milliseconds} ms");
            Assert.Equal([501], page.Evaluate<int[]>("[...document.querySelectorAll('#transcript > .entry')].map((row) => Number(row.dataset.number))"));
            Assert.Equal("", page.Evaluate<string>("tpClear.focusShown()"));
            return 0;
        });
    }

    [Fact]
    public void Focus_on_the_pinned_strip_or_on_Clear_lands_on_a_shown_control_when_their_entries_leave()
    {
        OperateAtCssViewport(800, 580, [
            .. ReadySession(ThemeChoice.Light, memoryCount: 0),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
            Deliver(Entry(InProgress(17) with { TranslatedText = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out.", 40)) })),
        ], Probes, page =>
        {
            var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Wheel(list[0], list[1], -400);
            page.WaitForScrollSettled("transcript");
            page.Deliver(Entry(Voiced(18)));
            Assert.True(page.Evaluate<bool>("tpClear.visible('transcript-jump')"), "No pinned strip");
            page.Evaluate<bool>("(document.getElementById('transcript-jump').focus(), true)");
            page.Deliver(TranscriptClearMessages.Cleared([18]));
            Assert.Equal("", page.Evaluate<string>("tpClear.focusShown()"));

            // Clear focused when only the long entry in progress is left: focus stays on a shown control.
            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-confirm-button");
            Assert.Equal("clear-transcript", page.Evaluate<string>("document.activeElement.id"));
            page.Evaluate<bool>("(document.getElementById('transcript').scrollTop = 1e6, true)");
            page.Deliver(TranscriptClearMessages.Cleared([.. Enumerable.Range(1, 16)]));
            Assert.Equal("", page.Evaluate<string>("tpClear.focusShown()"));
            return 0;
        });
    }

    // A reader scrolled up while an utterance arrives, then clearing what finished: what is left fits the list, so the
    // hold ends with the strip, and the next entries follow instead of pinning a copy of a row already in view. In the
    // smaller dock the strip takes all of the list's room, and what is left fits only once it goes.
    [Theory]
    [InlineData(1280, 800, false, 1)]
    [InlineData(800, 580, true, 1)]
    [InlineData(739, 457, true, 8)]
    public void Clearing_down_to_what_fits_ends_the_hold_and_the_next_entries_follow(int width, int height, bool dock, int sentences)
    {
        var text = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out.", sentences));
        OperateAtCssViewport(width, height, [
            .. ReadySession(ThemeChoice.Light, memoryCount: 0, inCall: dock),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
        ], Probes, page =>
        {
            if (dock)
            {
                page.ClickId("nav-hotkeys");
            }

            ScrollUp(page, -600);
            page.Deliver(Entry(InProgress(17) with { TranslatedText = text }));
            Assert.True(page.Evaluate<bool>("tpClear.visible('transcript-jump')"), "No pinned strip before the clear");

            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-confirm-button");
            page.Deliver(TranscriptClearMessages.Cleared([.. Enumerable.Range(1, 16)]));
            Assert.Equal("", page.Evaluate<string>("tpClear.following([17])"));

            page.Deliver(Entry(Voiced(17) with { Revision = 5, TranslatedText = text }));
            page.Deliver(Entry(Voiced(18)));
            Assert.Equal("", page.Evaluate<string>("tpClear.following([17, 18])"));
            return 0;
        });
    }

    // In the dock the strip takes most of the list's room: rows left that fit only once the strip is gone still end the
    // hold, whether the strip's entry left with the cleared ones or is still in progress.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Clearing_ends_the_hold_where_what_is_left_fits_without_the_strip(bool stripEntryCleared)
    {
        OperateAtCssViewport(800, 580, [
            .. ReadySession(ThemeChoice.Dark, memoryCount: 0, inCall: true),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
            Deliver(Entry(InProgress(17) with { Direction = Direction.Incoming })),
        ], Probes, page =>
        {
            page.ClickId("nav-hotkeys");
            ScrollUp(page, -2000);
            page.Deliver(Entry(stripEntryCleared
                ? Voiced(18) with { TranslatedText = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out.", 8)) }
                : InProgress(18) with { Direction = Direction.Incoming }));
            Assert.True(page.Evaluate<bool>("tpClear.visible('transcript-jump')"), "No pinned strip before the clear");

            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-confirm-button");
            page.Deliver(TranscriptClearMessages.Cleared(stripEntryCleared ? [.. Enumerable.Range(1, 16), 18] : [.. Enumerable.Range(1, 16)]));
            Assert.Equal("", page.Evaluate<string>(stripEntryCleared ? "tpClear.following([17])" : "tpClear.following([17, 18])"));

            page.Deliver(Entry(InProgress(19)));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"), "The next entry pinned the strip again");
            return 0;
        });
    }

    // A capture with no words leaving while the dock is minimized: once restored, what is left fits, so the next entry
    // follows as it would have with the dock open.
    [Fact]
    public void A_withdrawal_while_the_dock_is_minimized_ends_the_hold_once_restored_where_what_is_left_fits()
    {
        OperateAtCssViewport(533, 387, [
            .. ReadySession(ThemeChoice.Light, memoryCount: 0, inCall: true),
            Deliver(Entry(Voiced(1))),
            Deliver(Entry(InProgress(2) with { TranslatedText = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out.", 6)) })),
        ], Probes, page =>
        {
            page.ClickId("nav-hotkeys");
            ScrollUp(page, -600);
            page.Deliver(Entry(InProgress(3) with { Direction = Direction.Incoming }));
            Assert.True(page.Evaluate<bool>("tpClear.visible('transcript-jump')"), "No pinned strip before minimizing");

            page.ClickId("dock-minimize");
            page.Deliver(TranscriptWithdrawalMessages.Withdrawn(2));
            page.Deliver(TranscriptWithdrawalMessages.Withdrawn(3));
            page.ClickId("dock-restore");
            page.Deliver(Entry(InProgress(4)));
            Assert.Equal("", page.Evaluate<string>("tpClear.following([1, 4])"));
            return 0;
        });
    }

    // A list that still scrolls after a row below the reader leaves stays held, even within a row of its bottom: the
    // strip keeps its entry and the list does not move.
    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(800, 580, true)]
    public void A_held_list_that_still_scrolls_keeps_its_hold_when_a_row_below_the_reader_leaves(int width, int height, bool dock)
    {
        OperateAtCssViewport(width, height, [
            .. ReadySession(ThemeChoice.Light, memoryCount: 0, inCall: dock),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
        ], Probes, page =>
        {
            if (dock)
            {
                page.ClickId("nav-hotkeys");
            }

            ScrollUp(page, -600);
            page.Deliver(Entry(InProgress(17)));
            page.Deliver(Entry(InProgress(18) with { Direction = Direction.Incoming }));
            var top = page.Evaluate<double>("""
                (() => {
                  const list = document.getElementById('transcript');
                  list.scrollTop = list.scrollHeight - list.clientHeight - list.lastElementChild.offsetHeight - 10;
                  list.dispatchEvent(new Event('scroll'));
                  return list.scrollTop;
                })()
                """);

            page.Deliver(TranscriptWithdrawalMessages.Withdrawn(18));
            Assert.True(page.Evaluate<bool>("tpClear.visible('pinned-entry-17')"), "The strip no longer shows entry 17");
            Assert.Equal(top, page.Evaluate<double>("document.getElementById('transcript').scrollTop"));
            Assert.True(page.Evaluate<bool>("(() => { const list = document.getElementById('transcript'); return list.scrollHeight > list.clientHeight; })()"));
            return 0;
        });
    }

    // Clear leaving one entry in progress taller than the list: the list still scrolls, so the reader's hold stays.
    [Fact]
    public void Clearing_down_to_one_entry_taller_than_the_list_keeps_the_hold()
    {
        OperateAtCssViewport(1280, 800, [
            .. ReadySession(ThemeChoice.Light, memoryCount: 0),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
        ], Probes, page =>
        {
            ScrollUp(page, -600);
            page.Deliver(Entry(InProgress(17) with { TranslatedText = string.Join(" ", Enumerable.Repeat("Two enemies on the right, watch out.", 120)) }));
            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-confirm-button");
            page.Deliver(TranscriptClearMessages.Cleared([.. Enumerable.Range(1, 16)]));
            Assert.True(page.Evaluate<bool>("(() => { const list = document.getElementById('transcript'); return list.children.length === 1 && list.scrollHeight > list.clientHeight; })()"),
                "The entry left does not overflow the list");
            Assert.True(page.Evaluate<bool>("tpClear.visible('transcript-jump')"), "The hold ended on a list that still scrolls");
            return 0;
        });
    }

    [Fact]
    public void The_box_is_offered_only_while_memory_holds_something()
    {
        OperateAtCssViewport(1280, 800, [.. ReadySession(ThemeChoice.Light, memoryCount: 0), Deliver(Entry(Voiced(1)))], Probes, page =>
        {
            page.ClickId("clear-transcript");
            Assert.True(page.Evaluate<bool>("document.getElementById('clear-transcript-memory').disabled"));
            page.ClickId("clear-transcript-memory");
            page.ClickId("clear-transcript-confirm-button");
            Assert.Equal(["{}"], ClearIntents(page));
            return 0;
        });
    }

    [Fact]
    public void The_count_follows_entries_finishing_and_arriving_while_the_confirmation_is_open()
    {
        OperateAtCssViewport(1280, 800, [
            .. ReadySession(ThemeChoice.Light, memoryCount: 1),
            .. Enumerable.Range(1, 9).Select(number => Deliver(Entry(Voiced(number)))),
            Deliver(Entry(InProgress(10))),
        ], Probes, page =>
        {
            page.ClickId("clear-transcript");
            AssertAsks(page, "Clear 9 finished entries?", "1 entry still in progress stays.");
            page.Deliver(Entry(Voiced(10) with { Revision = 5 }));
            AssertAsks(page, "Clear 10 finished entries?", "");
            page.Deliver(Entry(InProgress(11)));
            AssertAsks(page, "Clear 10 finished entries?", "1 entry still in progress stays.");
            return 0;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cleared_or_withdrawn_row_takes_its_open_popovers_out_of_the_body(bool cleared)
    {
        OperateAtCssViewport(1280, 800, [.. ReadySession(ThemeChoice.Dark, memoryCount: 0), Deliver(Entry(Timed(1))), Deliver(Entry(Timed(2)))], Probes, page =>
        {
            page.ClickId("entry-1-delay-button");
            Assert.True(page.Evaluate<bool>("tpClear.visible('entry-1-delay-steps')"));
            page.Deliver(cleared ? TranscriptClearMessages.Cleared([1]) : TranscriptWithdrawalMessages.Withdrawn(1));
            Assert.Equal("", page.Evaluate<string>("tpClear.orphans(1)"));

            page.ClickId("entry-2-copy");
            Assert.True(page.Evaluate<bool>("tpClear.visible('entry-2-copy-menu')"));
            page.Deliver(cleared ? TranscriptClearMessages.Cleared([2]) : TranscriptWithdrawalMessages.Withdrawn(2));
            Assert.Equal("", page.Evaluate<string>("tpClear.orphans(2)"));
            Assert.Equal(0, page.Evaluate<int>("document.querySelectorAll('body > .info-popover:not([hidden]), body > .chip-menu:not([hidden])').length"));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-empty').checkVisibility()"));
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void Clearing_after_the_call_closes_the_dock_and_keeps_focus_on_a_visible_control(int width, int height, ThemeChoice theme)
    {
        OperateAtCssViewport(width, height, [.. ReadySession(theme, memoryCount: 0), Deliver(Entry(Voiced(1))), Deliver(Entry(Voiced(2)))], Probes, page =>
        {
            page.ClickId("nav-general");
            Assert.True(page.Evaluate<bool>("tpClear.visible('live-transcript-dock')"));
            page.ClickId("clear-transcript");
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Equal("clear-transcript", page.Evaluate<string>("document.activeElement.id"));
            Assert.Empty(ClearIntents(page));
            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-confirm-button");
            Assert.Equal(["{}"], ClearIntents(page));

            page.Deliver(TranscriptClearMessages.Cleared([1, 2]));

            Assert.False(page.Evaluate<bool>("tpClear.visible('live-transcript-dock')"));
            Assert.True(page.Evaluate<bool>("document.activeElement !== document.body && tpClear.visible(document.activeElement.id)"),
                "Focus left on a hidden control: " + page.Evaluate<string>("document.activeElement.id"));

            // On Session the list is empty again, and Clear's focus lands on a visible control too.
            page.ClickId("nav-session");
            page.Deliver(Entry(Voiced(3)));
            page.ClickId("clear-transcript");
            page.ClickId("clear-transcript-confirm-button");
            page.Deliver(TranscriptClearMessages.Cleared([3]));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-empty').checkVisibility()"));
            Assert.True(page.Evaluate<bool>("document.activeElement !== document.body && tpClear.visible(document.activeElement.id)"),
                "Focus left on a hidden control: " + page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    private static void AssertAsks(PointerSession page, string question, string inProgress)
    {
        Assert.True(page.Evaluate<bool>("tpClear.visible('clear-transcript-confirm')"), "The confirmation is not shown");
        Assert.Equal(question, page.TextOf("clear-transcript-question"));
        Assert.Equal((inProgress + " Conversation memory stays unless you clear it too.").TrimStart(), page.TextOf("clear-transcript-stays"));
        Assert.Equal("", page.Evaluate<string>("tpClear.popoverFits()"));
    }

    private static void ScrollUp(PointerSession page, double delta)
    {
        var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
        page.Wheel(list[0], list[1], delta);
        page.WaitForScrollSettled("transcript");
    }

    private static string[] ClearIntents(PointerSession page) =>
        [.. page.Intents().Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(intent => (string?)intent["name"] == "clear-transcript")
            .Select(intent => intent["arguments"]!.ToJsonString())];

    private static string Entry(TranscriptEntry entry) => WindowMessages.Entry(entry, replayed: false);

    private static TranscriptEntry Voiced(int number) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local);

    private static TranscriptEntry InProgress(int number) => Voiced(number) with { Revision = 3, Outcome = null, Delay = null };

    private static TranscriptEntry Timed(int number) => Voiced(number) with
    {
        Steps = new StepTimes(TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(200), TimeSpan.Zero, null),
    };

    private static PageStep[] ReadySession(ThemeChoice theme, int memoryCount, bool inCall = false) => Ready(theme, memoryCount, inCall).Steps;

    private static (PageStep[] Steps, JsonObject View) Ready(ThemeChoice theme, int memoryCount, bool inCall = false)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();
        if (inCall)
        {
            Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        }

        var view = JsonNode.Parse(app.View.ToJsonString())!.AsObject();
        view["recentConversation"]!["count"] = memoryCount;
        view["recentConversation"]!["canEmpty"] = memoryCount > 0;
        return ([.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())], view);
    }

    private const string Probes = """
        window.tpClear = {
          visible: (id) => { const each = document.getElementById(id); return Boolean(id && each && each.checkVisibility({ visibilityProperty: true })); },
          // The head's controls inside the head and the window, nothing overflowing it.
          headFits: () => {
            const head = document.getElementById('session-view').querySelector('.pane-head');
            const box = head.getBoundingClientRect();
            if (head.scrollWidth > head.clientWidth + 1) return 'The head overflows: ' + head.scrollWidth + ' > ' + head.clientWidth;
            for (const each of head.querySelectorAll('button')) {
              if (!each.checkVisibility({ visibilityProperty: true })) continue;
              const own = each.getBoundingClientRect();
              if (own.left < box.left - 1 || own.right > box.right + 1 || own.right > innerWidth || own.bottom > innerHeight) return '#' + each.id + ' leaves the head: ' + JSON.stringify(own);
              if (each.scrollWidth > each.clientWidth + 1) return '#' + each.id + ' clips its text';
            }
            return '';
          },
          oneRow: () => {
            const head = document.querySelector('.live-transcript-dock .pane-head');
            const heading = head.querySelector('h1').getBoundingClientRect();
            const clear = document.getElementById('clear-transcript').getBoundingClientRect();
            return Math.abs(clear.top + clear.height / 2 - (heading.top + heading.height / 2)) > 3 || head.getBoundingClientRect().height > 34
              ? 'Clear is not on the heading\'s row: ' + JSON.stringify(clear) + ' ' + JSON.stringify(heading) : '';
          },
          popoverFits: () => {
            const popover = document.getElementById('clear-transcript-confirm');
            const box = popover.getBoundingClientRect();
            if (box.left < 0 || box.top < 0 || box.right > innerWidth || box.bottom > innerHeight) return 'The confirmation leaves the window: ' + JSON.stringify(box);
            if (popover.scrollHeight > popover.clientHeight + 1) return 'The confirmation scrolls its content';
            for (const id of ['clear-transcript-cancel', 'clear-transcript-confirm-button', 'clear-transcript-memory']) {
              const own = document.getElementById(id).getBoundingClientRect();
              if (own.left < box.left || own.right > box.right || own.bottom > box.bottom) return '#' + id + ' leaves the confirmation';
              const hit = document.elementFromPoint(own.left + own.width / 2, own.top + own.height / 2);
              if (!document.getElementById(id).contains(hit)) return '#' + id + ' is covered by ' + (hit && (hit.id || hit.className));
            }
            return '';
          },
          // Where focus is: a shown control inside the window and every box clipping it, never the page itself.
          focusShown: () => {
            const focused = document.activeElement;
            if (!focused || focused === document.body) return 'Focus is on the page itself';
            if (!focused.checkVisibility({ visibilityProperty: true }) || focused.disabled) return '#' + focused.id + ' is hidden or disabled';
            const own = focused.getBoundingClientRect();
            for (let box = focused.parentElement; box; box = box.parentElement) {
              const style = getComputedStyle(box);
              if (style.overflowY === 'visible' && style.overflowX === 'visible') continue;
              const clip = box.getBoundingClientRect();
              if (own.top < clip.top - 1 || own.bottom > clip.bottom + 1) return '#' + focused.id + ' is scrolled out of #' + box.id;
            }
            return own.top >= 0 && own.bottom <= innerHeight ? '' : '#' + focused.id + ' is outside the window';
          },
          // The time the page takes to handle a host message, delivered as the host delivers it.
          timed: (message) => {
            const started = performance.now();
            window.chrome.webview.dispatchEvent(new MessageEvent('message', { data: message }));
            return performance.now() - started;
          },
          // The list holds exactly `numbers`, shows no pinned strip, and has room to show its rows.
          following: (numbers) => {
            const list = document.getElementById('transcript');
            const rows = [...list.querySelectorAll(':scope > .entry')].map((row) => Number(row.dataset.number));
            if (rows.join() !== numbers.join()) return 'The list holds ' + rows.join();
            if (!document.getElementById('transcript-pinned').hidden) return 'The strip still shows ' + document.getElementById('transcript-jump').textContent;
            return list.clientHeight > 0 ? '' : 'The list has no room';
          },
          // A row's Copy menu and delay steps, gone from the body with it.
          orphans: (number) => ['entry-' + number + '-copy-menu', 'entry-' + number + '-delay-steps', 'entry-' + number + '-copy']
            .filter((id) => document.getElementById(id)).join(','),
        };
        """;
}
