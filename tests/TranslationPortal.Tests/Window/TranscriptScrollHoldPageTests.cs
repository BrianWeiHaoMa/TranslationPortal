using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The reader's place in the transcript (G18): scrolled up past the bottom row, on Session or in the dock, arriving
/// entries and revisions leave the list where the reader put it, and a strip pinned under it shows the entry whose
/// voiced text is being revealed, whole up to the list's height and before it is acknowledged, with "↓ N new" counting
/// distinct entries. That button, or a scroll back to the bottom, jumps there and ends the strip. Through the page's
/// files in headless Edge, the composed app supplying the view.
/// </summary>
public sealed class TranscriptScrollHoldPageTests
{
    private static TranscriptEntry Earlier(int number) => new(number, 4, Direction.Outgoing, $"{number}番目の発話です", $"This is utterance number {number}",
        UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

    private static TranscriptEntry Arriving(int number, int revision, string? recognized = null, string? translated = null,
        TimeSpan? delay = null, UtteranceOutcome? outcome = null) => new(number, revision, Direction.Outgoing, recognized, translated, outcome, null, delay,
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

    private const string Translation = "Two enemies on the right, watch out";

    private static readonly string LongRecognized = string.Concat(Enumerable.Repeat(
        "右に敵が二人いる、気をつけて。回復するから少し待って、そのあと一緒に高台を取りに行こう。弾が足りないなら分けるよ。", 12));

    [Theory]
    [InlineData(false, 1280, 800)]
    [InlineData(false, 800, 580)]
    [InlineData(true, 1280, 800)]
    [InlineData(true, 800, 580)]
    public void Scrolled_up_the_list_holds_and_the_strip_shows_an_earlier_entrys_voiced_text_before_it_is_acknowledged(bool dock, int width, int height)
    {
        var page = RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            // A capture beginning keeps the dock open; following, the list shows its newest row.
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
            Inspect(new { following = true }),
            Inspect(new { scrollTo = "top" }),
            Inspect(new { held = true, noStrip = true }),
            Deliver(WindowMessages.Entry(Arriving(17, 2, "右に敵が二人いる"))),
            Inspect(new { held = true, strip = 17, count = 1 }),
            Deliver(WindowMessages.Entry(Arriving(18, 1))),
            Inspect(new { held = true, strip = 18, count = 2 }),
            // The earlier entry's voiced text arrives behind the newer capture.
            Deliver(WindowMessages.Entry(Arriving(17, 3, "右に敵が二人いる", Translation))),
            Inspect(new { held = true, strip = 17, count = 2, sameWidth = true }),
            Deliver(WindowMessages.Entry(Arriving(18, 2, "左の建物に入った"))),
            Inspect(new { held = true, strip = 17, count = 2 }),
            Deliver(WindowMessages.Entry(Arriving(17, 4, "右に敵が二人いる", Translation, TimeSpan.FromMilliseconds(700)))),
            // Voiced, it no longer awaits its voicing: the latest entry takes the strip.
            Deliver(WindowMessages.Entry(Arriving(17, 5, "右に敵が二人いる", Translation, TimeSpan.FromMilliseconds(700), UtteranceOutcome.Voiced))),
            Inspect(new { held = true, strip = 18, count = 2 }),
            Deliver(WindowMessages.Entry(Arriving(18, 3, "左の建物に入った", "She went into the building on the left"))),
            Inspect(new { held = true, strip = 18, count = 2 }),
            NoHorizontalOverflow(),
            Click("transcript-jump"),
            Inspect(new { following = true, noStrip = true }),
            Deliver(WindowMessages.Entry(Arriving(19, 1))),
            Inspect(new { following = true, noStrip = true }),
        ], InspectHold);

        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(17, 3)], "The earlier entry's voiced text was acknowledged unseen.");
        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(17, 4)], "Voicing started on an unseen text.");
        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(18, 3)], "The newer entry's voiced text was acknowledged unseen.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_scroll_back_to_the_bottom_ends_the_strip_and_the_place_survives_moving_to_the_dock_and_back(bool startInDock)
    {
        RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
            .. startInDock ? [Click("nav-engines")] : Array.Empty<PageStep>(),
            Inspect(new { scrollTo = 400 }),
            Deliver(WindowMessages.Entry(Arriving(17, 2, "右に敵が二人いる"))),
            Inspect(new { held = true, strip = 17, count = 1 }),
            Click(startInDock ? "dock-open-session" : "nav-engines"),
            Inspect(new { place = true, strip = 17, count = 1 }),
            Deliver(WindowMessages.Entry(Arriving(18, 1))),
            Inspect(new { held = true, strip = 18, count = 2 }),
            Click(startInDock ? "nav-engines" : "nav-session"),
            Inspect(new { place = true, strip = 18, count = 2 }),
            Inspect(new { scrollTo = "bottom" }),
            Inspect(new { following = true, noStrip = true }),
            Deliver(WindowMessages.Entry(Arriving(18, 2, "左の建物に入った", "She went into the building on the left"))),
            Inspect(new { following = true, noStrip = true }),
        ], InspectHold);
    }

    [Fact]
    public void The_pages_own_reveal_of_an_earlier_text_never_starts_a_hold()
    {
        RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            Deliver(WindowMessages.Entry(Arriving(17, 2, "長い発話"))),
            .. Enumerable.Range(18, 8).Select(number => Deliver(WindowMessages.Entry(Arriving(number, 2, $"{number}番目")))),
            Deliver(WindowMessages.Entry(Arriving(17, 3, "長い発話", string.Join("\n", Enumerable.Range(1, 9).Select(n => $"Line {n}: keep the corridor clear."))))),
            // The scroll event the page's reveal causes reaches the page after its update.
            Inspect(new { pageScrollEvent = true }),
            Deliver(WindowMessages.Entry(Arriving(26, 1))),
            Inspect(new { following = true, noStrip = true }),
        ], InspectHold);
    }

    [Theory]
    [InlineData(false, 1280, 800)]
    [InlineData(true, 800, 580)]
    public void The_strip_shows_a_voiced_text_whole_up_to_the_lists_height_and_scrolls_within_itself_beyond(bool dock, int width, int height)
    {
        var lines = string.Join("\n", Enumerable.Range(1, 3).Select(n => $"Line {n}: keep the corridor clear."));
        var huge = string.Join(" ", Enumerable.Range(1, 45).Select(n => $"Segment {n}: gather at the north entrance and keep the line clear."));
        var page = RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            .. dock ? [Click("nav-audio-devices")] : Array.Empty<PageStep>(),
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
            Inspect(new { scrollTo = "top" }),
            Deliver(WindowMessages.Entry(Arriving(17, 2, "短い発話", lines))),
            Inspect(new { held = true, strip = 17, count = 1, whole = true }),
            // A long recognized line above a fitting translation: the translation is what must show.
            Deliver(WindowMessages.Entry(Arriving(18, 2, LongRecognized, lines))),
            Inspect(new { held = true, strip = 18, count = 2, voicedWhole = true }),
            Deliver(WindowMessages.Entry(Arriving(19, 1))),
            Deliver(WindowMessages.Entry(Arriving(19, 2, "とても長い発話のテスト", huge))),
            Inspect(new { held = true, strip = 19, count = 3, oversized = true }),
            NoHorizontalOverflow(),
        ], InspectHold);

        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(17, 2)], "A fitting multi-line text was clipped in the strip.");
        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(18, 2)], "A fitting text under a long recognized line was hidden in the strip.");
        Assert.True(page.TranslationStartVisibleWhenPosted[page.AcknowledgmentIndex(19, 2)], "An oversized text's start was hidden when acknowledged.");
    }

    // Heights near the strip's: in the dock (a strip of about 150 px under a 22 px status line, its voiced lines 14 px),
    // 8 lines fit the strip but not below its status line, and 7 fit below it though not below the strip's 30 px scroll
    // padding; on Session the status sits beside the texts, so 27 lines that fit the strip of about 650 px fit whole.
    [Theory]
    [InlineData(true, 800, 580, 8, "underStatus")]
    [InlineData(true, 800, 580, 7, "belowStatus")]
    [InlineData(false, 1280, 800, 27, "belowStatus")]
    public void A_voiced_text_near_the_strips_height_starts_below_its_status_line_and_shows_whole_when_it_fits_there(bool dock, int width, int height,
        int lineCount, string band)
    {
        var lines = string.Join("\n", Enumerable.Range(1, lineCount).Select(n => $"Line {n}: keep the corridor clear."));
        var page = RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
            Inspect(new { scrollTo = "top" }),
            Deliver(WindowMessages.Entry(Arriving(18, 2, LongRecognized, lines))),
            Inspect(new { held = true, strip = 18, count = 1, band }),
        ], InspectHold);

        Assert.True(page.TranslationStartVisibleWhenPosted[page.AcknowledgmentIndex(18, 2)], "The voiced text's start was covered when acknowledged.");
        if (band == "belowStatus")
        {
            Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(18, 2)], "A voiced text that fits below the status line was clipped.");
        }
    }

    [Fact]
    public void The_place_survives_the_last_outcome_with_nothing_live_and_the_dock_stays()
    {
        RunAtCssViewport(800, 580, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            Click("nav-profiles"),
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
            Inspect(new { scrollTo = 60 }),
            // The last pending entry reaches its outcome with nothing live: "the docked transcript, once the run has
            // entries, stays through every change of mode", so the dock and the reader's place stay.
            Deliver(WindowMessages.Entry(Arriving(17, 2, "右に敵が二人いる", Translation, TimeSpan.FromMilliseconds(700), UtteranceOutcome.Voiced))),
            Inspect(new { dockShown = true, place = true }),
            Deliver(WindowMessages.Entry(Arriving(18, 1))),
            Inspect(new { place = true, strip = 18, count = 2 }),
        ], InspectHold);
    }

    [Fact]
    public void A_resize_moving_the_list_and_a_focused_copy_keep_the_hold_and_a_scroll_not_yet_announced_counts()
    {
        RunAtCssViewport(1280, 800, [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
            // The reader's scroll, its event not yet delivered when the next revision arrives.
            Inspect(new { scrollTo = 120, quiet = true }),
            Deliver(WindowMessages.Entry(Arriving(17, 2, "右に敵が二人いる"))),
            Inspect(new { held = true, strip = 17, count = 1 }),
            // The browser moves the list when it changes size; that is not the reader returning to the bottom.
            Inspect(new { resizeToBottom = true }),
            Deliver(WindowMessages.Entry(Arriving(18, 1))),
            Inspect(new { held = true, strip = 18, count = 2 }),
            Inspect(new { restoreSize = true }),
            FocusId("entry-16-copy"),
            Inspect(new { scrollTo = 0 }),
            // A revision of the focused row's entry keeps its Copy focused without moving the list.
            Deliver(WindowMessages.Entry(Earlier(16) with { Revision = 5 })),
            Inspect(new { held = true, strip = 18, count = 3, focused = "entry-16-copy" }),
        ], InspectHold);
    }

    [Theory]
    [InlineData("nav-session")]
    [InlineData("nav-profiles")]
    public void A_resize_while_following_keeps_the_newest_line_or_the_text_awaiting_its_voicing_in_view(string view)
    {
        PageStep[] entries = [
            .. ReadySession(), Click(view),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            // Still being recognized: the dock stays open on another view.
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
        ];
        // The browser moves a list it lays out again at another size (its scroll anchoring), then says so; following,
        // the list goes back to its newest line.
        RunAtCssViewport(1280, 800, [.. entries, Inspect(new { following = true }), Inspect(new { reflow = 0.5 }), Inspect(new { following = true, noStrip = true })], InspectHold);

        // A voiced text awaiting its voicing, revealed at its start above newer rows, is revealed again.
        RunAtCssViewport(1280, 800, [
            .. entries, Deliver(WindowMessages.Entry(Arriving(17, 2, "右に敵が二人いる", Translation))),
            .. Enumerable.Range(18, 3).Select(number => Deliver(WindowMessages.Entry(Arriving(number, 1)))),
            Inspect(new { reflow = 0.2 }), TextInView("entry-17-translated"), Inspect(new { noStrip = true }),
        ], InspectHold);
    }

    [Theory]
    [InlineData(false, 1280, 800, 900, 800)]
    [InlineData(false, 800, 580, 1280, 800)]
    [InlineData(true, 1280, 800, 900, 800)]
    public void Scrolling_back_to_the_bottom_after_a_width_resize_ends_the_hold_and_hides_the_pinned_strip(
        bool dock, int startWidth, int startHeight, int nextWidth, int nextHeight)
    {
        PageStep[] initial = [
            .. ReadySession(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(WindowMessages.Entry(Earlier(number)))),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            Deliver(WindowMessages.Entry(Arriving(17, 1))),
        ];

        OperateAtCssViewport(startWidth, startHeight, initial, "", page =>
        {
            // Wheel up into history with real pointer input so the transcript enters hold.
            var list = page.Evaluate<Rect>("(() => { const r = document.getElementById('transcript').getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; })()");
            page.Wheel(list.Left + list.Width / 2, list.Top + list.Height / 2, -1600);
            Assert.True(page.WaitForScrollSettled("transcript", "list.scrollTop < (list.scrollHeight - list.clientHeight) - 100"));

            // New activity while held shows the pinned strip.
            page.Deliver(WindowMessages.Entry(Arriving(17, 2, "右に敵が二人いる", Translation)));
            page.Deliver(WindowMessages.Entry(Arriving(18, 1)));
            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"));
            Assert.Equal("↓ 2 new", page.TextOf("transcript-jump"));

            // Resize viewport width (and height when maximizing/snapping) and let ResizeObserver settle on a painted frame.
            page.ResizeViewport(nextWidth, nextHeight);
            page.Evaluate<bool>("new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(true))))");
            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"));
            var gapAfterResize = page.Evaluate<double>("(() => { const l = document.getElementById('transcript'); return l.scrollHeight - l.clientHeight - l.scrollTop; })()");
            Assert.True(gapAfterResize > 100, $"Expected transcript to remain scrolled above the bottom after resize, but gap was {gapAfterResize} px.");

            // Wheel back to the bottom with real wheel input; the pinned strip must dismiss and end the hold.
            var resized = page.Evaluate<Rect>("(() => { const r = document.getElementById('transcript').getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; })()");
            for (var attempt = 0; attempt < 6; attempt++)
            {
                if (page.Evaluate<double>("(() => { const l = document.getElementById('transcript'); return l.scrollHeight - l.clientHeight - l.scrollTop; })()") <= 1)
                    break;
                page.Wheel(resized.Left + resized.Width / 2, resized.Top + resized.Height / 2, 2400);
                page.WaitForScrollSettled("transcript");
            }

            var gap = page.Evaluate<double>("(() => { const l = document.getElementById('transcript'); return l.scrollHeight - l.clientHeight - l.scrollTop; })()");
            Assert.True(gap <= 1, $"Expected wheel to reach bottom, but gap was {gap} px.");
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"),
                "Pinned strip stayed visible after scrolling back to the bottom following a width resize.");

            // A subsequent entry is followed automatically with no pinned strip.
            page.Deliver(WindowMessages.Entry(Arriving(19, 1, "新しい発話", "A new utterance")));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"));
            var followGap = page.Evaluate<double>("(() => { const l = document.getElementById('transcript'); return l.scrollHeight - l.clientHeight - l.scrollTop; })()");
            Assert.True(followGap <= 1, $"Subsequent entry was not followed automatically (gap {followGap} px).");
            return true;
        });
    }

    [Fact]
    public void After_a_width_resize_while_held_a_bar_shrinking_and_growing_above_the_list_keeps_hovered_Copy_steady()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        app.Edge.AddVirtualCable();
        app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
        var ready = app.View.ToJsonString();
        headphones.Remove();
        app.Settle();
        var headphonesMissing = app.View.ToJsonString();

        var entries = Enumerable.Range(1, 24).Select(number => Deliver(WindowMessages.Entry(
            new TranscriptEntry(number, 4, Direction.Outgoing, $"テスト発話 {number}", $"Test utterance {number}",
                UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(500), IsTest: true)))).ToArray();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Take(1).Select(Deliver), Deliver(cableMissing), .. entries], "", page =>
        {
            // Wheel up into history (leaving headroom above and below) and resize viewport width.
            var list = page.Evaluate<Rect>("(() => { const r = document.getElementById('transcript').getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; })()");
            page.Wheel(list.Left + list.Width / 2, list.Top + list.Height / 2, -600);
            Assert.True(page.WaitForScrollSettled("transcript", "list.scrollTop < (list.scrollHeight - list.clientHeight) - 100 && list.scrollTop > 120"));

            page.ResizeViewport(900, 800);
            page.Evaluate<bool>("new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(true))))");

            var targetId = page.Evaluate<string>("""
                (() => {
                  const list = document.getElementById('transcript').getBoundingClientRect();
                  const btn = [...document.querySelectorAll('#transcript .entry-copy')].find(el => {
                    const r = el.getBoundingClientRect();
                    return r.top >= list.top + 80 && r.bottom <= list.bottom - 80;
                  });
                  return btn?.id ?? '';
                })()
                """);
            Assert.NotEqual("", targetId);
            var barBefore = page.Evaluate<Rect>("(() => { const r = document.getElementById('session-entries-bar').getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; })()");
            var copyBefore = page.Evaluate<Rect>($"(() => {{ const r = document.getElementById('{targetId}').getBoundingClientRect(); return {{ left: r.left, top: r.top, width: r.width, height: r.height }}; }})()");
            var px = copyBefore.Left + copyBefore.Width / 2;
            var py = copyBefore.Top + copyBefore.Height / 2;
            var hitExpr = $"document.elementFromPoint({px.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {py.ToString(System.Globalization.CultureInfo.InvariantCulture)})?.closest('button')?.id ?? ''";
            page.Move(px, py);

            // Bar shrinks when VB-CABLE becomes ready: hovered Copy keeps its viewport position and remains hit-tested under the pointer.
            page.Deliver(ready);
            var barAfterShrink = page.Evaluate<Rect>("(() => { const r = document.getElementById('session-entries-bar').getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; })()");
            Assert.True(barAfterShrink.Height < barBefore.Height - 10,
                $"Expected session-entries-bar to shrink from {barBefore.Height} px, got {barAfterShrink.Height} px.");
            var copyAfterShrink = page.Evaluate<Rect>($"(() => {{ const r = document.getElementById('{targetId}').getBoundingClientRect(); return {{ left: r.left, top: r.top, width: r.width, height: r.height }}; }})()");
            Assert.True(Math.Abs(copyAfterShrink.Top - copyBefore.Top) <= 1.0 && Math.Abs(copyAfterShrink.Left - copyBefore.Left) <= 1.0,
                $"After bar shrank, {targetId} shifted from ({copyBefore.Left},{copyBefore.Top}) to ({copyAfterShrink.Left},{copyAfterShrink.Top}).");
            Assert.Equal(targetId, page.Evaluate<string>(hitExpr));

            // Bar grows when headphones disconnect: hovered Copy still keeps its viewport position and remains hit-tested under the pointer.
            page.Deliver(headphonesMissing);
            var barAfterGrow = page.Evaluate<Rect>("(() => { const r = document.getElementById('session-entries-bar').getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; })()");
            Assert.True(barAfterGrow.Height > barAfterShrink.Height + 10,
                $"Expected session-entries-bar to grow from {barAfterShrink.Height} px, got {barAfterGrow.Height} px.");
            var copyAfterGrow = page.Evaluate<Rect>($"(() => {{ const r = document.getElementById('{targetId}').getBoundingClientRect(); return {{ left: r.left, top: r.top, width: r.width, height: r.height }}; }})()");
            Assert.True(Math.Abs(copyAfterGrow.Top - copyBefore.Top) <= 1.0 && Math.Abs(copyAfterGrow.Left - copyBefore.Left) <= 1.0,
                $"After bar grew, {targetId} shifted from ({copyBefore.Left},{copyBefore.Top}) to ({copyAfterGrow.Left},{copyAfterGrow.Top}).");
            Assert.Equal(targetId, page.Evaluate<string>(hitExpr));
            return true;
        });
    }

    private sealed record Rect(double Left, double Top, double Width, double Height);

    private static PageStep[] ReadySession()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private const string InspectHold = """
        function inspectPage(step) {
          const list = document.getElementById('transcript');
          const strip = document.getElementById('transcript-pinned');
          const fail = (words) => { throw new Error(words + ' (' + JSON.stringify(step) + ')'); };
          const gap = () => list.scrollHeight - list.clientHeight - list.scrollTop;
          // The first row at the list's top edge, and the share of it above that edge.
          function firstRow() {
            const top = list.getBoundingClientRect().top + list.clientTop;
            const row = [...list.children].find(each => each.getBoundingClientRect().bottom > top);
            return { id: row.id, share: (top - row.getBoundingClientRect().top) / row.offsetHeight };
          }
          if (step.scrollTo) {
            // The reader's own scroll: the position, then the event the browser sends after it.
            list.scrollTop = step.scrollTo === 'top' ? 0 : step.scrollTo === 'bottom' ? list.scrollHeight : step.scrollTo;
            if (!step.quiet) list.dispatchEvent(new Event('scroll'));
            window.readerTop = list.scrollTop;
            window.readerRow = firstRow();
            return;
          }
          if (step.resizeToBottom) {
            // As a smaller window would: the list shrinks and the browser moves it, then says so.
            list.style.flex = '0 0 ' + Math.round(list.clientHeight * 0.6) + 'px';
            list.scrollTop = list.scrollHeight;
            list.dispatchEvent(new Event('scroll'));
            window.readerTop = list.scrollTop;
            return;
          }
          if (step.reflow) {
            // As a smaller window would: the list shrinks, the browser moves it within its new range, then says so.
            list.style.flex = '0 0 ' + Math.round(list.clientHeight * 0.6) + 'px';
            list.style.maxHeight = Math.round(list.clientHeight * 0.6) + 'px';
            list.scrollTop = Math.round((list.scrollHeight - list.clientHeight) * step.reflow);
            list.dispatchEvent(new Event('scroll'));
            return;
          }
          if (step.restoreSize) {
            list.style.flex = '';
            list.dispatchEvent(new Event('scroll'));
            window.readerTop = list.scrollTop;
            return;
          }
          if (step.dockShown && document.getElementById('live-transcript-dock').hidden) fail('The dock is hidden');
          if (step.place) {
            const row = firstRow();
            if (row.id !== window.readerRow.id || Math.abs(row.share - window.readerRow.share) > 0.05) fail('The reader was at ' + JSON.stringify(window.readerRow) + ', now ' + JSON.stringify(row));
            window.readerTop = list.scrollTop;
          }
          if (step.focused && document.activeElement?.id !== step.focused) fail('Focus is on #' + document.activeElement?.id);
          if (step.pageScrollEvent) {
            if (gap() < 40) fail('The reveal left the list at its bottom');
            list.dispatchEvent(new Event('scroll'));
            return;
          }
          if (list.clientHeight === 0 && !step.oversized && !step.voicedWhole && !step.band) fail('The list is not shown');
          if (step.held && list.scrollTop !== window.readerTop) fail('The list moved from ' + window.readerTop + ' to ' + list.scrollTop);
          if (step.following && gap() > 1) fail('The list is ' + gap() + ' px above its bottom');
          if (step.noStrip && !strip.hidden) fail('The strip is shown');
          if (step.strip) {
            if (strip.hidden) fail('No strip');
            const rows = strip.querySelectorAll('.entry');
            if (rows.length !== 1 || rows[0].id !== 'pinned-entry-' + step.strip) fail('The strip shows ' + [...rows].map(row => row.id));
            const jump = document.getElementById('transcript-jump');
            if (jump.textContent !== '↓ ' + step.count + ' new') fail('The button says ' + jump.textContent);
            if (strip.querySelector('.entry-copy')) fail('The strip has a Copy');
            for (const each of strip.querySelectorAll('[id]')) {
              if (document.querySelectorAll('#' + CSS.escape(each.id)).length !== 1) fail('Two elements are #' + each.id);
            }
            if (!document.getElementById('entry-' + step.strip + '-copy')) fail('The list row lost its Copy');
            const pane = list.parentElement.getBoundingClientRect();
            const box = strip.getBoundingClientRect();
            if (box.bottom > pane.bottom + 0.5 || box.top < list.getBoundingClientRect().top - 0.5) fail('The strip leaves the pane');
            const hit = document.elementFromPoint(jump.getBoundingClientRect().left + 4, jump.getBoundingClientRect().top + 4);
            if (!jump.contains(hit)) fail('The button is covered');
            const voiced = document.getElementById('pinned-entry-' + step.strip + '-translated');
            const row = strip.querySelector('.transcript-pinned-row');
            if (step.whole && (!window.standInTextVisible(voiced) || row.scrollHeight > row.clientHeight)) fail('The row is not whole');
            if (step.voicedWhole && !window.standInTextVisible(voiced)) fail('The voiced text is not whole');
            if (step.band) {
              // The case this step pins, from the strip as laid out: where the status line covers the texts' columns, and the
              // strip's scroll padding, which is not that.
              const status = strip.querySelector('.entry-meta').getBoundingClientRect();
              const voicedBox = voiced.getBoundingClientRect();
              const covers = status.width > 0 && status.left < voicedBox.right && status.right > voicedBox.left;
              const statusBand = covers ? status.bottom - row.getBoundingClientRect().top - row.clientTop : 0;
              const padding = parseFloat(getComputedStyle(row).scrollPaddingTop);
              const fits = step.band === 'underStatus'
                ? voiced.offsetHeight <= row.clientHeight && voiced.offsetHeight > row.clientHeight - statusBand
                : voiced.offsetHeight <= row.clientHeight - statusBand && voiced.offsetHeight > row.clientHeight - padding;
              if (!fits) fail('The voiced text is ' + voiced.offsetHeight + ' px in a ' + row.clientHeight + ' px strip under a ' + statusBand + ' px status line');
              if (covers && voicedBox.top < status.bottom - 0.5) fail('The voiced text starts under the status line');
              if (step.band === 'belowStatus' && !window.standInTextVisible(voiced)) fail('The voiced text is not whole');
            }
            // Wrapped as wide as in the list, a text that fits the list fits the strip.
            const listed = document.getElementById('entry-' + step.strip + '-translated');
            if (step.sameWidth && Math.abs(voiced.getBoundingClientRect().width - listed.getBoundingClientRect().width) > 0.5) fail('The strip narrows the text');
            if (step.oversized) {
              if (row.scrollHeight <= row.clientHeight) fail('The oversized text does not scroll within the strip');
              if (!window.standInTextVisible(voiced, 'first')) fail('The start of the oversized text is hidden');
              row.scrollTop = row.scrollHeight;
              if (!window.standInTextVisible(voiced, 'last')) fail('The end of the oversized text cannot be reached');
            }
          }
        }
        """;
}
