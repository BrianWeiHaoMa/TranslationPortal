using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Replay on the transcript (G18): each entry the host holds for replay shows a Replay button beside its Copy, exactly
/// those entries whichever of replay-state and the entries arrives first; it sends replay-entry by pointer and key, shows
/// the one playing as pressed, hands focus to its row's Copy when it hides, never appears in the pinned strip, and names
/// an assigned replay hotkey in its tooltip. Operated by real pointer and keys through the page's files in headless Edge.
/// </summary>
public sealed class TranscriptReplayPageTests
{
    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void Replay_starts_stops_and_hands_over_by_pointer_and_keys_and_hides_with_its_entry(int width, int height, ThemeChoice theme)
    {
        OperateAtCssViewport(width, height, [
            .. ReadySession(theme),
            Deliver(Entry(Voiced(1))), Deliver(Entry(Voiced(2))), Deliver(Entry(Voiced(3) with { Outcome = UtteranceOutcome.CutShort })),
            Deliver(State([1, 2], null)),
        ], Probes, page =>
        {
            Assert.Equal("1,2", page.Evaluate<string>("tpReplay.shown()"));
            Assert.Equal("", page.Evaluate<string>("tpReplay.fits(1) + tpReplay.fits(2)"));
            Assert.Equal("Replay in headphones", page.Evaluate<string>("document.getElementById('entry-1-replay').getAttribute('aria-label')"));
            Assert.Contains("F6 replays the latest", page.Evaluate<string>("document.getElementById('entry-2-replay').title"), StringComparison.Ordinal);

            // Pointer: start, shown pressed once the host says it plays, and the same button asks again to stop it.
            page.ClickId("entry-1-replay");
            Assert.Equal(["1"], ReplayIntents(page));
            page.Deliver(State([1, 2], 1));
            Assert.Equal(("true", "Stop replay"), (Pressed(page, 1), page.Evaluate<string>("document.getElementById('entry-1-replay').getAttribute('aria-label')")));
            Assert.Equal("false", Pressed(page, 2));
            Assert.Equal("", page.Evaluate<string>("tpReplay.fits(1)"));
            page.ClickId("entry-1-replay");
            Assert.Equal(["1", "1 stop"], ReplayIntents(page));
            page.Deliver(State([1, 2], null));
            Assert.Equal("false", Pressed(page, 1));

            // Keys: another row's button, focused, takes over with Enter and with Space.
            page.Evaluate<bool>("(document.getElementById('entry-2-replay').focus(), true)");
            page.KeyWithText("Enter", 0x0D, "\r");
            page.Deliver(State([1, 2], 2));
            page.KeyWithText(" ", 0x20, " ");
            Assert.Equal(["1", "1 stop", "2", "2 stop"], ReplayIntents(page));
            page.Deliver(State([1, 2], 1));
            Assert.Equal(("true", "false"), (Pressed(page, 1), Pressed(page, 2)));

            // An entry the host lets go of while its button has focus: focus goes to its Copy, not the page. The one
            // playing keeps its Stop though the bound let it go.
            Assert.Equal("entry-2-replay", page.Evaluate<string>("document.activeElement.id"));
            page.Deliver(State([], 1));
            Assert.Equal(("1", "true"), (page.Evaluate<string>("tpReplay.shown()"), Pressed(page, 1)));
            Assert.Equal("entry-2-copy", page.Evaluate<string>("document.activeElement.id"));

            // Cleared: the rows go with their buttons and focus lands on a shown control.
            page.ClickId("entry-1-replay");
            page.Deliver(TranscriptClearMessages.Cleared([1, 2, 3]));
            page.Deliver(State([], null));
            Assert.Equal("", page.Evaluate<string>("tpReplay.shown()"));
            Assert.True(page.Evaluate<bool>("document.activeElement !== document.body && document.activeElement.checkVisibility()"),
                "Focus left on a hidden control: " + page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_reloaded_page_shows_replay_on_exactly_the_held_entries_whichever_arrives_first(bool stateFirst)
    {
        PageStep[] entries = [Deliver(Entry(Voiced(4))), Deliver(Entry(Voiced(5))), Deliver(Entry(Voiced(6)))];
        PageStep[] state = [Deliver(State([5, 6], 6))];
        OperateAtCssViewport(1280, 800, [.. ReadySession(ThemeChoice.Light), .. stateFirst ? state.Concat(entries) : entries.Concat(state)], Probes, page =>
        {
            Assert.Equal("5,6", page.Evaluate<string>("tpReplay.shown()"));
            Assert.Equal(("false", "true"), (Pressed(page, 5), Pressed(page, 6)));
            // A later revision of a held entry keeps its button as it was.
            page.Deliver(Entry(Voiced(6) with { Revision = 6 }));
            Assert.Equal(("5,6", "true"), (page.Evaluate<string>("tpReplay.shown()"), Pressed(page, 6)));
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_pinned_strip_keeps_the_jump_as_its_only_button(int width, int height)
    {
        OperateAtCssViewport(width, height, [
            .. ReadySession(ThemeChoice.Dark),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
            Deliver(State([.. Enumerable.Range(7, 10)], null)),
        ], Probes, page =>
        {
            var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Wheel(list[0], list[1], -4000);
            page.WaitForScrollSettled("transcript");
            page.Deliver(Entry(Voiced(17) with { Revision = 1, Outcome = null, Delay = null }));
            page.Deliver(Entry(Voiced(17)));
            page.Deliver(State([.. Enumerable.Range(8, 10)], null));

            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"), "The strip is not shown");
            Assert.Equal("transcript-jump", page.Evaluate<string>(
                "[...document.getElementById('transcript-pinned').querySelectorAll('button')].filter((each) => !each.inert).map((each) => each.id).join()"));
            Assert.Equal(0, page.Evaluate<int>("document.getElementById('transcript-pinned').querySelectorAll('.entry-replay').length"));
            Assert.Equal("8,9,10,11,12,13,14,15,16,17", page.Evaluate<string>("tpReplay.shown()"));
            return 0;
        });
    }

    // Replay appearing on wide rows after they arrived changes no row's height, so the reader's first scroll up holds.
    [Fact]
    public void Replay_shown_after_its_rows_moves_nothing_so_a_scroll_up_still_holds_the_reader()
    {
        OperateAtCssViewport(1280, 800, [
            .. ReadySession(ThemeChoice.Light),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number)))),
        ], Probes, page =>
        {
            var heights = page.Evaluate<string>("[...document.querySelectorAll('#transcript > .entry')].map((row) => row.offsetHeight).join()");
            page.Deliver(State([.. Enumerable.Range(7, 10)], null));
            Assert.Equal(heights, page.Evaluate<string>("[...document.querySelectorAll('#transcript > .entry')].map((row) => row.offsetHeight).join()"));

            var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Wheel(list[0], list[1], -300);
            page.WaitForScrollSettled("transcript");
            page.Deliver(Entry(Voiced(17) with { Revision = 2, Outcome = null, Delay = null }));

            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"), "The reader's place was not held");
            Assert.True(page.Evaluate<bool>("(() => { const list = document.getElementById('transcript'); return list.scrollHeight - list.clientHeight - list.scrollTop > 50; })()"),
                "The list jumped to the newest entry");
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, true)]
    [InlineData(533, 387, false)]
    public void Replay_appearing_beside_a_long_status_keeps_the_readers_next_scroll_theirs(int width, int height, bool dock)
    {
        // Narrow rows keep no room for Replay: in the docked transcript its arrival wraps a long delay and the Test marker.
        OperateAtCssViewport(width, height, [
            .. ReadySession(ThemeChoice.Light),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            .. Enumerable.Range(1, 16).Select(number => Deliver(Entry(Voiced(number) with
                { IsTest = number % 2 == 0, Delay = TimeSpan.FromSeconds(number < 9 ? 1 : 123.4) }))),
        ], Probes, page =>
        {
            page.Deliver(State([.. Enumerable.Range(7, 10)], null));
            var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Wheel(list[0], list[1], -200);
            page.WaitForScrollSettled("transcript");
            page.Deliver(Entry(Voiced(17) with { Revision = 2, Outcome = null, Delay = null }));

            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-pinned').hidden"), "The reader's place was not held");
            Assert.True(page.Evaluate<bool>("(() => { const list = document.getElementById('transcript'); return list.scrollHeight - list.clientHeight - list.scrollTop > 50; })()"),
                "The list jumped to the newest entry");
            return 0;
        });
    }

    private static string Pressed(PointerSession page, int number) =>
        page.Evaluate<string>("document.getElementById('entry-" + number + "-replay').getAttribute('aria-pressed')");

    private static string[] ReplayIntents(PointerSession page) =>
        [.. page.Intents().Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(intent => (string?)intent["name"] == "replay-entry")
            .Select(intent => (string)intent["arguments"]!["number"]! + ((string?)intent["arguments"]!["stop"] == "true" ? " stop" : ""))];

    private static string State(int[] available, int? playing) => ReplayMessages.State(new ReplayState(available, playing));

    private static string Entry(TranscriptEntry entry) => WindowMessages.Entry(entry, replayed: false);

    private static TranscriptEntry Voiced(int number) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local);

    private static PageStep[] ReadySession(ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Keyboard.KeyNames[(0x40, false, 0)] = "F6";
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Replay, Hotkey.FromScanCode(0x40, false, HotkeyModifiers.None)).IsSaved);
        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private const string Probes = """
        window.tpReplay = {
          // The numbers of the rows whose Replay is shown, in list order.
          shown: () => [...document.querySelectorAll('#transcript > .entry')]
            .filter((row) => row.querySelector('.entry-replay')?.checkVisibility({ visibilityProperty: true }))
            .map((row) => row.dataset.number).join(),
          // A row's Replay inside its row and the window, beside its Copy without overlapping it, and the one hit there.
          fits: (number) => {
            const button = document.getElementById('entry-' + number + '-replay');
            const copy = document.getElementById('entry-' + number + '-copy');
            // Where the reader would scroll to reach it, as a pointer click does.
            button.scrollIntoView({ block: 'nearest' });
            const own = button.getBoundingClientRect();
            const row = button.closest('.entry').getBoundingClientRect();
            const other = copy.getBoundingClientRect();
            if (own.width < 20 || own.height < 20) return '#' + button.id + ' is too small: ' + JSON.stringify(own);
            if (own.left < row.left || own.right > row.right || own.top < row.top || own.bottom > row.bottom) return '#' + button.id + ' leaves its row';
            if (own.right > innerWidth || own.bottom > innerHeight) return '#' + button.id + ' leaves the window';
            if (own.left < other.right && other.left < own.right && own.top < other.bottom && other.top < own.bottom) return '#' + button.id + ' overlaps its Copy';
            const hit = document.elementFromPoint(own.left + own.width / 2, own.top + own.height / 2);
            return button.contains(hit) ? '' : '#' + button.id + ' is covered by ' + (hit && (hit.id || hit.className));
          },
        };
        """;
}
