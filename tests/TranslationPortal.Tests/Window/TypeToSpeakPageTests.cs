using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Type to speak (G7, G29) at the bottom of the transcript pane, on Session and in the dock: opened by pointer or key,
/// its line sent once by Enter or Send through the host's real Directions, cleared only by its own acceptance and kept
/// with the reason on refusal; Enter inside an input method's composition sends nothing; Escape folds it back; it waits
/// for the host's canSayText while a test is being prepared; and it hands focus on when it goes. Operated by real
/// pointer and keys through the page's files in headless Edge, the docked head kept on one row.
/// </summary>
public sealed class TypeToSpeakPageTests
{
    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void A_line_goes_out_once_by_key_and_by_pointer_and_clears_only_on_its_own_acceptance(int width, int height, ThemeChoice theme)
    {
        using var app = Translating(theme);
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-type-field').hidden"), "The field starts open");

            // Pointer opens it; the field takes the keys.
            page.ClickId("transcript-type-open");
            Assert.Equal("transcript-type-input", page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-type-send').disabled"), "Send is on with nothing typed");

            // Enter sends once; while unanswered neither Enter nor Send sends again.
            page.TypeText("右に敵が二人いる");
            page.KeyWithText("Enter", 0x0D, "\r");
            page.KeyWithText("Enter", 0x0D, "\r");
            page.ClickId("transcript-type-send");
            Assert.Equal(["右に敵が二人いる"], SaidLines(page));
            var relayed = page.Relay(app, 0);
            Assert.Equal("", page.Evaluate<string>("document.getElementById('transcript-type-input').value"));
            // The host's entry for it shows the line as recognized at once (G7).
            Assert.Contains("右に敵が二人いる", page.Evaluate<string>("document.querySelector('#transcript > .entry:last-child').textContent"), StringComparison.Ordinal);

            // Send by pointer; the line typed on meanwhile stays when the earlier line's acceptance arrives.
            page.TypeText("Hello there");
            page.ClickId("transcript-type-send");
            page.TypeText(" again");
            relayed = page.Relay(app, relayed);
            Assert.Equal(["右に敵が二人いる", "Hello there"], SaidLines(page));
            Assert.Equal("Hello there again", page.Evaluate<string>("document.getElementById('transcript-type-input').value"));

            // A refusal keeps the line and says why beside it, inside the bar.
            page.Evaluate<bool>("(() => { const input = document.getElementById('transcript-type-input'); input.select(); return true; })()");
            page.TypeText("!!!");
            page.KeyWithText("Enter", 0x0D, "\r");
            relayed = page.Relay(app, relayed);
            Assert.Equal("!!!", page.Evaluate<string>("document.getElementById('transcript-type-input').value"));
            Assert.Equal("Type some words to speak.", page.TextOf("transcript-type-feedback"));
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            Assert.Equal("", page.Evaluate<string>("document.getElementById('note')?.textContent.trim() ?? ''"));

            // A pasted line longer than the host takes arrives whole and is refused with the reason, never cut short.
            var tooLong = string.Concat(Enumerable.Repeat("word ", 400)) + "no";
            page.Evaluate<bool>("(() => { const input = document.getElementById('transcript-type-input'); input.select(); return true; })()");
            page.TypeText(tooLong);
            page.ClickId("transcript-type-send");
            page.Relay(app, relayed);
            Assert.Equal(tooLong, page.Evaluate<string>("document.getElementById('transcript-type-input').value"));
            Assert.Equal("A typed line holds at most 2,000 characters.", page.TextOf("transcript-type-feedback"));
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            page.Evaluate<bool>("(() => { const input = document.getElementById('transcript-type-input'); input.select(); return true; })()");
            page.TypeText("!!!");

            // Escape folds it and gives the keys back to its button; Enter there opens it again with the draft.
            page.Key("Escape", 0x1B);
            Assert.Equal(("transcript-type-open", true), (page.Evaluate<string>("document.activeElement.id"),
                page.Evaluate<bool>("document.getElementById('transcript-type-field').hidden")));
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Equal(("transcript-type-input", "!!!"), (page.Evaluate<string>("document.activeElement.id"),
                page.Evaluate<string>("document.getElementById('transcript-type-input').value")));
            return 0;
        });
    }

    [Fact]
    public void Enter_while_an_input_method_composes_commits_and_sends_nothing()
    {
        using var app = Translating(ThemeChoice.Light);
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            page.ClickId("transcript-type-open");
            // Whether the field's own handler cancelled each Enter, read once it has run.
            page.Evaluate<bool>("(window.enterCancelled = [], addEventListener('keydown', (event) => { if (event.key === 'Enter') enterCancelled.push(event.defaultPrevented); }), true)");
            page.Compose("みぎ");
            // Windows' input methods report the composing Enter as key code 229.
            page.Key("Enter", 229);
            page.TypeText("右");
            Assert.Empty(SaidLines(page));
            // The composing Enter is the input method's to commit with: the field leaves its default alone.
            Assert.Equal("false", page.Evaluate<string>("enterCancelled.join()"));
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Equal(["右"], SaidLines(page));
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(533, 387)]
    public void A_test_being_prepared_shows_the_bar_but_sends_nothing_until_the_host_is_ready(int width, int height)
    {
        using var app = Translating(ThemeChoice.Dark);
        var preparing = View(app, mode: "off", testActive: true, canSayText: false);
        var ready = View(app, mode: "off", testActive: true, canSayText: true);
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(preparing)], Probes, page =>
        {
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            page.ClickId("transcript-type-open");
            page.TypeText("テスト");
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-type-send').disabled"), "Send is on while the test is prepared");
            Assert.Equal("Ready once the headphone test starts", page.Evaluate<string>("document.getElementById('transcript-type-input').placeholder"));
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Empty(SaidLines(page));

            page.Deliver(ready);
            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-type-send').disabled"), "Send stays off once the test is ready");
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Equal(["テスト"], SaidLines(page));
            // Sent from a test, it says so, so the host never takes it into a call that began meanwhile (G29).
            Assert.Equal("true", page.Evaluate<string>("JSON.parse(window.standInPosted.filter((message) => JSON.parse(message).name === 'say-text').at(-1)).arguments.test"));
            return 0;
        });
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void Docked_the_bar_sits_under_the_list_the_head_keeps_one_row_and_focus_moves_on_when_it_goes(ThemeChoice theme)
    {
        using var app = Translating(theme);
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], Probes, page =>
        {
            page.ClickId("nav-profiles");
            Assert.Equal("", page.Evaluate<string>("tpType.headOneRow()"));
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            page.ClickId("transcript-type-open");
            Assert.Equal("", page.Evaluate<string>("tpType.headOneRow()"));
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            page.TypeText("Docked line");
            page.KeyWithText("Enter", 0x0D, "\r");
            page.Relay(app, 0);
            Assert.Equal(["Docked line"], SaidLines(page));
            Assert.Equal("", page.Evaluate<string>("document.getElementById('transcript-type-input').value"));

            // Minimized from the keyboard's field: focus lands on a shown control, never the page.
            page.ClickId("transcript-type-input");
            page.ClickId("dock-minimize");
            Assert.True(page.Evaluate<bool>("document.activeElement !== document.body && document.activeElement.checkVisibility()"),
                "Focus left on a hidden control: " + page.Evaluate<string>("document.activeElement.id"));
            page.ClickId("dock-restore");

            // Leaving translating with the field in use: the bar goes and the keys go to the mode now on.
            page.ClickId("transcript-type-input");
            page.Deliver(View(app, mode: "pass-through", testActive: false, canSayText: false));
            Assert.True(page.Evaluate<bool>("document.getElementById('transcript-type').hidden"), "The bar stayed in pass-through");
            Assert.Equal("outgoing-pass-through", page.Evaluate<string>("document.activeElement.id"));
            return 0;
        });
    }

    // Below a view (under 1100 px) neither the docked list nor the view above can spare a row: the bar stays on Session
    // and the dock keeps the list's room.
    [Theory]
    [InlineData(800, 580)]
    [InlineData(533, 387)]
    public void The_dock_below_a_view_leaves_the_bar_to_Session_and_keeps_its_list(int width, int height)
    {
        using var app = Translating(ThemeChoice.Dark);
        OperateAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver),
            Deliver(WindowMessages.Entry(Voiced(100), replayed: false)),
        ], Probes, page =>
        {
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            page.ClickId("nav-profiles");
            Assert.False(page.Evaluate<bool>("document.getElementById('transcript-type').checkVisibility()"), "The bar takes a row of the dock below the view");
            Assert.True(page.Evaluate<double>("document.getElementById('transcript').clientHeight") >= 40, "The docked list has no room for a row");
            page.ClickId("nav-session");
            Assert.Equal("", page.Evaluate<string>("tpType.fits()"));
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Opening_the_bar_under_a_list_at_its_newest_row_keeps_that_row_in_view(int width, int height)
    {
        using var app = Translating(ThemeChoice.Light);
        OperateAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver),
            .. Enumerable.Range(100, 16).Select(number => Deliver(WindowMessages.Entry(Voiced(number), replayed: false))),
        ], Probes, page =>
        {
            Assert.True(page.Evaluate<bool>("tpType.atNewest()"), "The list was not at its newest row before");
            page.ClickId("transcript-type-open");
            page.TypeText("A line");
            page.Evaluate<bool>("document.getElementById('transcript-type-feedback').textContent = 'A refusal long enough to wrap onto a second line of the bar at this width, and then some more words', true");
            page.Evaluate<bool>("new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(() => done(true))))");
            Assert.True(page.Evaluate<bool>("tpType.atNewest()"), "Opening the bar hid the newest row");
            return 0;
        });
    }

    private static string[] SaidLines(PointerSession page) =>
        [.. page.Intents().Select(text => JsonNode.Parse(text)!.AsObject())
            .Where(intent => (string?)intent["name"] == "say-text")
            .Select(intent => (string)intent["arguments"]!["text"]!)];

    // The latest view as the host sent it, with the outgoing mode, test, and readiness a test needs to show.
    private static string View(AppRig app, string mode, bool testActive, bool canSayText)
    {
        var view = JsonNode.Parse(app.ViewsSent.Last().ToJsonString())!.AsObject();
        view["outgoing"]!["mode"] = mode;
        view["outgoing"]!["canSayText"] = canSayText;
        view["headphoneTest"]!["active"] = testActive;
        return view.ToJsonString();
    }

    private static TranscriptEntry Voiced(int number) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local);

    private static AppRig Translating(ThemeChoice theme)
    {
        var app = new AppRig();
        try
        {
            app.MakeEverythingPresent();
            Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
            app.PageLoaded();
            app.Settle();
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
            app.Settle();
            Assert.True((bool)app.View["outgoing"]!["canSayText"]!);
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private const string Probes = """
        window.tpType = {
          // The bar at the bottom of the transcript pane, outside its head, inside the pane and the window, each shown
          // control big enough and the one hit at its middle.
          fits: () => {
            const bar = document.getElementById('transcript-type');
            const pane = document.getElementById('session-view');
            if (bar.hidden || !bar.checkVisibility()) return 'The bar is not shown';
            if (bar.parentElement !== pane || bar.closest('.pane-head')) return 'The bar is not the pane\'s own row';
            const own = bar.getBoundingClientRect();
            const box = pane.getBoundingClientRect();
            if (Math.abs(own.bottom - (box.bottom - 1)) > 1.5) return 'The bar is not at the pane\'s bottom: ' + own.bottom + ' / ' + box.bottom;
            if (own.left < box.left - 0.5 || own.right > box.right + 0.5 || own.top < box.top) return 'The bar leaves the pane';
            if (own.right > innerWidth || own.bottom > innerHeight) return 'The bar leaves the window';
            if (bar.scrollWidth > bar.clientWidth + 1) return 'The bar overflows';
            for (const each of bar.querySelectorAll('button, input, p')) {
              if (!each.checkVisibility()) continue;
              const rect = each.getBoundingClientRect();
              if (rect.left < own.left - 0.5 || rect.right > own.right + 0.5 || rect.top < own.top - 0.5 || rect.bottom > own.bottom + 0.5) return '#' + each.id + ' leaves the bar';
              if (each.tagName !== 'P' && (rect.height < 24 || rect.width < 24)) return '#' + each.id + ' is too small: ' + JSON.stringify(rect);
              if (each.tagName === 'INPUT' && rect.width < 120) return 'The field is only ' + rect.width + ' px wide';
              if (each.scrollWidth > each.clientWidth + 1 && each.tagName !== 'INPUT') return '#' + each.id + ' is cut';
              const hit = document.elementFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2);
              if (!each.contains(hit)) return '#' + each.id + ' is covered by ' + (hit && (hit.id || hit.className));
            }
            return '';
          },
          headOneRow: () => {
            const head = document.querySelector('.live-transcript-dock .pane-head');
            if (!head) return 'Not docked';
            const heading = head.querySelector('h1').getBoundingClientRect();
            const middle = heading.top + heading.height / 2;
            for (const each of head.querySelectorAll('button')) {
              if (!each.checkVisibility({ visibilityProperty: true })) continue;
              const box = each.getBoundingClientRect();
              if (Math.abs(box.top + box.height / 2 - middle) > 3) return '#' + each.id + ' is not on the heading\'s row';
            }
            return head.getBoundingClientRect().height > 34 ? 'The head is ' + head.getBoundingClientRect().height + ' px tall' : '';
          },
          atNewest: () => {
            const list = document.getElementById('transcript');
            const last = list.lastElementChild.getBoundingClientRect();
            const view = list.getBoundingClientRect();
            return list.scrollHeight > list.clientHeight && last.bottom <= view.bottom + 1 && last.bottom > view.top;
          },
        };
        """;
}
