using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Readings over the transcript (furigana over Japanese kanji, tone-marked pinyin over Mandarin hanzi): the header's
/// Readings switch, offered while a governing profile or a shown line uses either language and off at every load, asks
/// the host for each line's readings only after its row is shown and acknowledged (G18), shows them as ruby on Session,
/// in the dock and in the pinned strip, ignores answers for text no longer shown, and leaves every Copy as it was.
/// Operated by real pointer and keys through the page's files in headless Edge; the answers are the app's own readings.
/// </summary>
public sealed class TranscriptReadingsPageTests
{
    private static readonly TranscriptReadings Readings = new(AppContext.BaseDirectory);

    [Theory]
    [InlineData(1280, 800, true, true, ThemeChoice.Light)]
    [InlineData(1280, 800, false, true, ThemeChoice.Dark)]
    [InlineData(800, 580, false, false, ThemeChoice.Light)]
    [InlineData(800, 580, true, true, ThemeChoice.Dark)]
    [InlineData(533, 387, true, true, ThemeChoice.Light)]
    [InlineData(533, 387, false, false, ThemeChoice.Dark)]
    public void Readings_turn_on_and_off_by_pointer_and_keys_over_shown_and_arriving_lines_and_copy_stays_verbatim(int width, int height, bool dock, bool inCall, ThemeChoice theme)
    {
        OperateAtCssViewport(width, height, [.. Ready(theme, inCall), Deliver(Entry(Japanese(1))), Deliver(Entry(Mandarin(2)))], Probes, page =>
        {
            var answered = new HashSet<long>();
            if (dock)
            {
                page.ClickId("nav-hotkeys");
            }

            // Off at load; named and offered, and the head still fits (one row in the side dock during a call).
            Assert.True(page.Evaluate<bool>("tpReadings.visible('transcript-readings')"));
            Assert.Equal(("switch", "false", "Readings"), (page.Evaluate<string>("document.getElementById('transcript-readings').getAttribute('role')"),
                page.Evaluate<string>("document.getElementById('transcript-readings').getAttribute('aria-checked')"),
                page.Evaluate<string>("document.getElementById('transcript-readings').getAttribute('aria-label')")));
            AssertNone(page.Evaluate<string>("tpReadings.headFits()"));
            if (dock && inCall && width == 1280)
            {
                AssertNone(page.Evaluate<string>("tpReadings.oneRow()"));
            }

            Assert.Empty(ReadIntents(page));
            var copiedPlain = CopyEverything(page);

            // On by pointer: each readable line is asked for after its entry was acknowledged, and shows ruby once answered.
            page.ClickId("transcript-readings");
            Assert.Equal("true", page.Evaluate<string>("document.getElementById('transcript-readings').getAttribute('aria-checked')"));
            Assert.Equal(["右に敵が二人いる", "银行在哪里?"], ReadIntents(page).Select(intent => (string)intent["arguments"]!["text"]!));
            AssertNone(page.Evaluate<string>("tpReadings.askedAfterAcknowledging()"));
            Assert.Equal("", page.Evaluate<string>("tpReadings.rubies('entry-1-recognized')"));
            AnswerReadings(page, answered);
            Assert.Equal("右[みぎ] 敵[てき] 二人[ふたり]", page.Evaluate<string>("tpReadings.rubies('entry-1-recognized')"));
            Assert.Equal("银[yín] 行[háng] 在[zài] 哪[nǎ] 里[lǐ]", page.Evaluate<string>("tpReadings.rubies('entry-2-translated')"));
            Assert.Equal("", page.Evaluate<string>("tpReadings.rubies('entry-1-translated')"));
            AssertNone(page.Evaluate<string>("tpReadings.fits()"));
            AssertNone(page.Evaluate<string>("tpReadings.headFits()"));
            AssertNone(page.Evaluate<string>("tpReadings.noNote()"));

            // Every Copy writes what it wrote with Readings off.
            Assert.Equal(copiedPlain, CopyEverything(page));

            // An entry arriving while on is acknowledged first, then read.
            page.Deliver(Entry(Japanese(3) with { RecognizedText = "建物に入った" }));
            AssertNone(page.Evaluate<string>("tpReadings.askedAfterAcknowledging()"));
            AnswerReadings(page, answered);
            Assert.Equal("建物[たてもの] 入[はい]", page.Evaluate<string>("tpReadings.rubies('entry-3-recognized')"));

            if (dock && width == 800)
            {
                // Minimized and restored, the dock still shows its readings.
                page.ClickId("dock-minimize");
                page.ClickId("dock-restore");
                Assert.Equal("建物[たてもの] 入[はい]", page.Evaluate<string>("tpReadings.rubies('entry-3-recognized')"));
            }

            // Off by keyboard: the lines are their text again, with nothing asked anew; on again, from what is known.
            page.Evaluate<bool>("(document.getElementById('transcript-readings').focus(), true)");
            page.KeyWithText(" ", 0x20, " ");
            Assert.Equal("false", page.Evaluate<string>("document.getElementById('transcript-readings').getAttribute('aria-checked')"));
            Assert.Equal(0, page.Evaluate<int>("document.querySelectorAll('#transcript ruby').length"));
            Assert.Equal("建物に入った", page.TextOf("entry-3-recognized"));
            var asked = ReadIntents(page).Count;
            page.KeyWithText("Enter", 0x0D, "\r");
            Assert.Equal("true", page.Evaluate<string>("document.getElementById('transcript-readings').getAttribute('aria-checked')"));
            Assert.Equal(asked, ReadIntents(page).Count);
            Assert.Equal("右[みぎ] 敵[てき] 二人[ふたり]", page.Evaluate<string>("tpReadings.rubies('entry-1-recognized')"));
            AssertNone(page.Evaluate<string>("tpReadings.fits()"));
            return 0;
        });
    }

    [Fact]
    public void An_answer_for_text_no_longer_shown_is_shown_nowhere()
    {
        OperateAtCssViewport(1280, 800, [.. Ready(ThemeChoice.Light, inCall: true), Deliver(Entry(Japanese(1)))], Probes, page =>
        {
            var answered = new HashSet<long>();
            page.ClickId("transcript-readings");
            AnswerReadings(page, answered);

            // A revision replaces the text before its readings come: the old answer shows nothing, the new text is asked for.
            page.Deliver(Entry(Japanese(2) with { Revision = 2, Outcome = null, Delay = null, TranslatedText = null, RecognizedText = "東京" }));
            var first = ReadIntents(page)[^1];
            page.Deliver(Entry(Japanese(2) with { Revision = 3, Outcome = null, Delay = null, TranslatedText = null, RecognizedText = "先生" }));
            Answer(page, answered, first);
            Assert.Equal("", page.Evaluate<string>("tpReadings.rubies('entry-2-recognized')"));
            Assert.Equal("先生", page.TextOf("entry-2-recognized"));
            AnswerReadings(page, answered);
            Assert.Equal("先生[せんせい]", page.Evaluate<string>("tpReadings.rubies('entry-2-recognized')"));

            // Withdrawn or cleared before the answer: nothing comes back, and nothing is noted.
            page.Deliver(Entry(Japanese(3) with { RecognizedText = "銀行" }));
            page.Deliver(Entry(Japanese(4) with { RecognizedText = "電車" }));
            page.Deliver(TranscriptWithdrawalMessages.Withdrawn(3));
            page.Deliver(TranscriptClearMessages.Cleared([4]));
            AnswerReadings(page, answered);
            Assert.Equal(0, page.Evaluate<int>("document.querySelectorAll('#entry-3, #entry-4').length"));

            // Turned off before the answer: the line stays its text.
            page.Deliver(Entry(Japanese(5) with { RecognizedText = "大きい" }));
            page.ClickId("transcript-readings");
            AnswerReadings(page, answered);
            Assert.Equal("", page.Evaluate<string>("tpReadings.rubies('entry-5-recognized')"));
            Assert.Equal("大きい", page.TextOf("entry-5-recognized"));
            AssertNone(page.Evaluate<string>("tpReadings.noNote()"));

            // A refusal leaves the line as it is, notes nothing, and is not asked again while Readings stays on.
            page.ClickId("transcript-readings");
            page.Deliver(Entry(Japanese(6) with { RecognizedText = "雨" }));
            var refused = ReadIntents(page)[^1];
            page.Deliver(WindowMessages.Answer((long)refused["id"]!, IntentAnswer.No("Readings are shown over Japanese or Mandarin Chinese text only.")));
            Assert.Equal("雨", page.TextOf("entry-6-recognized"));
            AssertNone(page.Evaluate<string>("tpReadings.noNote()"));
            var count = ReadIntents(page).Count;
            page.Deliver(Entry(Japanese(7) with { RecognizedText = "雨" }));
            Assert.Equal(count, ReadIntents(page).Count);
            return 0;
        });
    }

    // A selection over a line keeps its text until let go; kana alone takes no readings and keeps its line as it was.
    [Fact]
    public void A_selected_line_keeps_its_text_until_let_go_and_kana_alone_changes_nothing()
    {
        OperateAtCssViewport(800, 580, [.. Ready(ThemeChoice.Light, inCall: false), Deliver(Entry(Japanese(1) with { RecognizedText = "建物に入った" })), Deliver(Entry(Japanese(2) with { RecognizedText = "ありがとう" }))], Probes, page =>
        {
            var answered = new HashSet<long>();
            var kanaHeight = page.Evaluate<double>("document.getElementById('entry-2-recognized').getBoundingClientRect().height");
            page.ClickId("transcript-readings");
            page.Evaluate<bool>("(getSelection().selectAllChildren(document.getElementById('entry-1-recognized')), true)");
            AnswerReadings(page, answered);
            Assert.Equal("建物に入った", page.Evaluate<string>("getSelection().toString()"));
            Assert.Equal("", page.Evaluate<string>("tpReadings.rubies('entry-1-recognized')"));
            page.Evaluate<bool>("(getSelection().removeAllRanges(), document.dispatchEvent(new Event('selectionchange')), true)");
            Assert.Equal("建物[たてもの] 入[はい]", page.Evaluate<string>("tpReadings.rubies('entry-1-recognized')"));
            Assert.Equal(kanaHeight, page.Evaluate<double>("document.getElementById('entry-2-recognized').getBoundingClientRect().height"), 0.5);
            Assert.False(page.Evaluate<bool>("'readings' in document.getElementById('entry-2-recognized').dataset"));
            return 0;
        });
    }

    [Fact]
    public void A_held_list_keeps_its_hold_and_the_pinned_strip_shows_the_same_readings()
    {
        PageStep[] entries = [.. Enumerable.Range(1, 14).Select(number => Deliver(Entry(Japanese(number))))];
        OperateAtCssViewport(1280, 800, [.. Ready(ThemeChoice.Dark, inCall: true), .. entries], Probes, page =>
        {
            var answered = new HashSet<long>();
            page.ClickId("transcript-readings");
            AnswerReadings(page, answered);
            var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Wheel(list[0], list[1], -600);
            page.WaitForScrollSettled("transcript");
            page.Deliver(Entry(Japanese(15) with { Revision = 2, Outcome = null, Delay = null, RecognizedText = "東京", TranslatedText = "Tokyo" }));
            Assert.True(page.Evaluate<bool>("!document.getElementById('transcript-pinned').hidden"), "No strip pinned under the held list");
            var top = page.Evaluate<double>("document.getElementById('transcript').scrollTop");
            AnswerReadings(page, answered);
            Assert.Equal("東京[とうきょう]", page.Evaluate<string>("tpReadings.rubies('pinned-entry-15-recognized')"));
            Assert.Equal("東京[とうきょう]", page.Evaluate<string>("tpReadings.rubies('entry-15-recognized')"));
            Assert.True(page.Evaluate<bool>("!document.getElementById('transcript-pinned').hidden"), "The hold ended");
            Assert.Equal(top, page.Evaluate<double>("document.getElementById('transcript').scrollTop"), 1);
            AssertNone(page.Evaluate<string>("tpReadings.fits()"));
            return 0;
        });
    }

    // Readings arriving over a long recognized line above it keep the voiced text awaiting its voicing in the strip's view (G18).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Readings_growing_a_pinned_row_keep_its_voiced_text_in_the_strips_view(bool cached)
    {
        const string Long = "東京駅の丸の内北口を出て、まっすぐ大手町の方向へ歩いて、二つ目の信号を右に曲がってください。"
            + "交差点を渡ったら、左手に大きな銀行が見えます。その建物の隣の細い道に入って、三軒目の喫茶店の前で待っていてください。";
        PageStep[] entries = [.. Enumerable.Range(1, 14).Select(number => Deliver(Entry(Japanese(number))))];
        OperateAtCssViewport(1280, 800, [.. Ready(ThemeChoice.Light, inCall: true), .. entries], Probes, page =>
        {
            var answered = new HashSet<long>();
            page.ClickId("nav-hotkeys");
            if (cached)
            {
                page.Deliver(Entry(Japanese(14) with { Revision = 5, RecognizedText = Long + Long + Long + Long }));
            }

            page.ClickId("transcript-readings");
            AnswerReadings(page, answered);
            var list = page.Evaluate<double[]>("(() => { const box = document.getElementById('transcript').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Wheel(list[0], list[1], -600);
            page.WaitForScrollSettled("transcript");
            page.Deliver(Entry(Japanese(15) with { Revision = 2, Outcome = null, Delay = null, RecognizedText = Long + Long + Long + Long, TranslatedText = "Leave Tokyo Station by the north exit and turn right at the second light." }));
            Assert.True(page.Evaluate<bool>("!document.getElementById('transcript-pinned').hidden"), "No strip pinned under the held list");
            AnswerReadings(page, answered);
            Assert.NotEqual("", page.Evaluate<string>("tpReadings.rubies('pinned-entry-15-recognized')"));
            AssertNone(page.Evaluate<string>("tpReadings.voicedShown()"));
            return 0;
        });
    }

    // A voiced text taller than the list, revealed from its start for voicing, stays there when its voicing ends, with
    // Readings on as with them off (G18): also below a newer capture still without text, and when only its readings make
    // it taller than the list. Each revision's row is built without readings.
    [Theory]
    [InlineData("ja", true, false, 40, false)]
    [InlineData("zh", true, false, 40, false)]
    [InlineData("ja", false, false, 40, false)]
    [InlineData("ja", true, true, 40, false)]
    [InlineData("zh", false, true, 40, false)]
    [InlineData("ja", true, false, 40, true)]
    [InlineData("ja", false, false, 40, true)]
    [InlineData("ja", true, false, 15, false)]
    public void A_tall_voiced_line_stays_at_its_start_when_its_voicing_ends(string language, bool readings, bool dock, int sentences, bool captureBelow)
    {
        var japanese = language == "ja";
        var sentence = japanese ? "東京駅の北口を出て、大きな銀行の前の信号を右に曲がってください。" : "从北京站的北口出来,在大银行前面的红绿灯向右转。";
        var voicing = new TranscriptEntry(7, 2, Direction.Outgoing, "Leave the station by the north exit and turn right at the light.",
            string.Concat(Enumerable.Repeat(sentence, sentences)), null, null, null,
            RecognizedLanguage: Language.English, TranslatedLanguage: japanese ? Language.Japanese : Language.MandarinChinese, Engine: EngineName.Gemini);
        PageStep[] entries = [.. Enumerable.Range(1, 6).Select(number => Deliver(Entry(number % 2 == 0 ? Mandarin(number) : Japanese(number))))];
        OperateAtCssViewport(800, 580, [.. Ready(ThemeChoice.Light, inCall: true), .. entries], Probes, page =>
        {
            var answered = new HashSet<long>();
            if (dock)
            {
                page.ClickId("nav-hotkeys");
            }

            if (readings)
            {
                page.ClickId("transcript-readings");
                AnswerReadings(page, answered);
            }

            page.Deliver(Entry(voicing));
            AnswerReadings(page, answered);
            if (captureBelow)
            {
                page.Deliver(Entry(new TranscriptEntry(8, 1, Direction.Incoming, null, null, null, null, null)));
            }

            page.Deliver(Entry(voicing with { Revision = 3, Delay = TimeSpan.FromMilliseconds(900) }));
            AnswerReadings(page, answered);
            Assert.Equal(readings, page.Evaluate<string>("tpReadings.rubies('entry-7-translated')") != "");
            AssertNone(page.Evaluate<string>("tpReadings.tallAtStart('entry-7-translated')"));
            const string Place = "[document.getElementById('transcript').scrollTop, document.getElementById('entry-7-translated').getBoundingClientRect().top]";
            var place = page.Evaluate<double[]>(Place);

            page.Deliver(Entry(voicing with { Revision = 4, Delay = TimeSpan.FromMilliseconds(900), Outcome = UtteranceOutcome.Voiced }));
            AnswerReadings(page, answered);
            Assert.Equal(readings, page.Evaluate<string>("tpReadings.rubies('entry-7-translated')") != "");
            Assert.Equal(place, page.Evaluate<double[]>(Place));
            AssertNone(page.Evaluate<string>("tpReadings.tallAtStart('entry-7-translated')"));
            return 0;
        });
    }

    [Fact]
    public void Readings_are_not_offered_on_a_call_without_japanese_or_mandarin()
    {
        var (steps, view) = ReadyWithView(ThemeChoice.Light, inCall: true);
        foreach (var profile in view["profiles"]!["items"]!.AsArray())
        {
            profile!["userLanguage"] = "en";
            profile["callLanguage"] = "es";
        }

        var spanish = Japanese(1) with { RecognizedText = "Two on the right", TranslatedText = "Dos a la derecha", RecognizedLanguage = Language.English, TranslatedLanguage = Language.Spanish };
        OperateAtCssViewport(1280, 800, [.. steps, Deliver(view.ToJsonString()), Deliver(Entry(spanish))], Probes, page =>
        {
            Assert.False(page.Evaluate<bool>("tpReadings.visible('transcript-readings')"));
            page.ClickId("nav-hotkeys");
            Assert.False(page.Evaluate<bool>("tpReadings.visible('transcript-readings')"));
            page.Deliver(Entry(Mandarin(2)));
            Assert.True(page.Evaluate<bool>("tpReadings.visible('transcript-readings')"));
            AssertNone(page.Evaluate<string>("tpReadings.oneRow()"));
            return 0;
        });
    }

    // In a docked head whose second row holds the controls under the headphone test's switch, Readings stays grouped
    // beside Copy on the right rather than stranded alone on the left edge (transcript.css, transcript-readings.css).
    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Docked_with_the_headphone_test_switch_readings_stays_grouped_beside_copy(int width, int height, ThemeChoice theme)
    {
        OperateAtCssViewport(width, height, [.. Ready(theme, inCall: false), Deliver(Entry(Japanese(1))), Deliver(Entry(Mandarin(2)))], Probes, page =>
        {
            var answered = new HashSet<long>();
            page.ClickId("nav-hotkeys");
            AssertNone(page.Evaluate<string>("tpReadings.headFits()"));
            var row = page.Evaluate<double[]>("""
                (() => {
                  const readings = document.getElementById('transcript-readings').getBoundingClientRect();
                  const copy = document.getElementById('copy-transcript').getBoundingClientRect();
                  return [readings.right, copy.left, Math.abs(readings.top + readings.height / 2 - (copy.top + copy.height / 2))];
                })()
                """);
            Assert.True(row[2] <= 3, $"Readings and Copy are not on the same row: vertical delta {row[2]:F1} px.");
            Assert.True(row[1] - row[0] is >= 0 and <= 12, $"Readings is stranded away from Copy: gap {row[1] - row[0]:F1} px.");

            page.ClickId("transcript-readings");
            AnswerReadings(page, answered);
            Assert.Equal("右[みぎ] 敵[てき] 二人[ふたり]", page.Evaluate<string>("tpReadings.rubies('entry-1-recognized')"));
            AssertNone(page.Evaluate<string>("tpReadings.headFits()"));
            AssertNone(page.Evaluate<string>("tpReadings.fits()"));
            return 0;
        });
    }

    private static void AssertNone(string problem) => Assert.True(problem.Length == 0, problem);

    private static List<JsonObject> ReadIntents(PointerSession page) =>
        [.. page.Intents().Select(text => JsonNode.Parse(text)!.AsObject()).Where(intent => (string?)intent["name"] == TranscriptReadingIntents.ReadName)];

    // The host's answer to each read-transcript not yet answered: the app's own readings, then acceptance.
    private static void AnswerReadings(PointerSession page, HashSet<long> answered)
    {
        foreach (var intent in ReadIntents(page).Where(intent => !answered.Contains((long)intent["id"]!)))
        {
            Answer(page, answered, intent);
        }
    }

    private static void Answer(PointerSession page, HashSet<long> answered, JsonObject intent)
    {
        var id = (long)intent["id"]!;
        Assert.True(answered.Add(id));
        Assert.True(LanguageNames.TryParse((string?)intent["arguments"]!["language"], out var language));
        page.Deliver(TranscriptReadingIntents.Message(id, Readings.Read((string)intent["arguments"]!["text"]!, language)));
        page.Deliver(WindowMessages.Answer(id, IntentAnswer.Yes));
    }

    // Whole-transcript Copy's choices and the first entry's, in order, as the clipboard received them.
    private static string[] CopyEverything(PointerSession page)
    {
        page.Evaluate<bool>("(window.standInClipboard.length = 0, true)");
        foreach (var button in new[] { "copy-transcript", "entry-1-copy", "entry-2-copy" })
        {
            page.ClickId(button);
            var choices = page.Evaluate<string[]>("[...document.querySelectorAll('#" + button + "-menu [role=menuitem]')].map((item) => item.id)");
            if (choices.Length > 0)
            {
                page.Key("Escape", 0x1B);
                foreach (var choice in choices)
                {
                    page.ClickId(button);
                    page.ClickId(choice);
                }
            }
        }

        return page.Evaluate<string[]>("window.standInClipboard.slice()");
    }

    private static string Entry(TranscriptEntry entry) => WindowMessages.Entry(entry, replayed: false);

    private static TranscriptEntry Japanese(int number) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Gemini);

    private static TranscriptEntry Mandarin(int number) => new(
        number, 4, Direction.Incoming, "Where is the bank?", "银行在哪里?", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.English, TranslatedLanguage: Language.MandarinChinese, Engine: EngineName.Gemini);

    private static PageStep[] Ready(ThemeChoice theme, bool inCall) => ReadyWithView(theme, inCall).Steps;

    private static (PageStep[] Steps, JsonObject View) ReadyWithView(ThemeChoice theme, bool inCall)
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
        return ([.. app.Sent.Select(Deliver)], view);
    }

    private const string Probes = """
        window.tpReadings = {
          visible: (id) => { const each = document.getElementById(id); return Boolean(each && each.checkVisibility({ visibilityProperty: true })); },
          // Each ruby of an element as base[reading].
          rubies: (id) => [...(document.getElementById(id)?.querySelectorAll('ruby') ?? [])]
            .map((ruby) => ruby.firstChild.textContent + '[' + ruby.querySelector('rt').textContent + ']').join(' '),
          // Every reading inside its line, so none is clipped by the list or laid over the line above; every shown line inside the list.
          fits: () => {
            for (const rt of document.querySelectorAll('.line rt')) {
              if (!rt.checkVisibility()) continue;
              const line = rt.closest('.line').getBoundingClientRect();
              const own = rt.getBoundingClientRect();
              if (own.top < line.top - 0.5 || own.bottom > line.bottom + 0.5) return 'The reading ' + rt.textContent + ' leaves its line: ' + JSON.stringify(own) + ' ' + JSON.stringify(line);
            }
            const list = document.getElementById('transcript');
            if (list.scrollWidth > list.clientWidth + 1) return 'The list overflows sideways';
            return '';
          },
          headFits: () => {
            const head = document.getElementById('session-view').querySelector('.pane-head');
            const box = head.getBoundingClientRect();
            if (head.scrollWidth > head.clientWidth + 1) return 'The head overflows: ' + head.scrollWidth + ' > ' + head.clientWidth;
            for (const each of head.querySelectorAll('button')) {
              if (!each.checkVisibility({ visibilityProperty: true })) continue;
              const own = each.getBoundingClientRect();
              if (own.left < box.left - 1 || own.right > box.right + 1 || own.right > innerWidth || own.bottom > innerHeight) return '#' + each.id + ' leaves the head: ' + JSON.stringify(own);
              if (each.scrollWidth > each.clientWidth + 1) return '#' + each.id + ' clips its text';
              const hit = document.elementFromPoint(own.left + own.width / 2, own.top + own.height / 2);
              if (!each.contains(hit)) return '#' + each.id + ' is covered by ' + (hit && (hit.id || hit.className));
            }
            return '';
          },
          // The docked head on one row: Readings, Copy, Clear, Open Session and Minimize on the heading's row.
          oneRow: () => {
            const head = document.querySelector('.live-transcript-dock .pane-head');
            if (!head) return 'No docked head';
            const heading = head.querySelector('h1').getBoundingClientRect();
            const middle = heading.top + heading.height / 2;
            for (const id of ['transcript-readings', 'copy-transcript', 'clear-transcript', 'dock-open-session', 'dock-minimize']) {
              const own = document.getElementById(id);
              if (!own || !own.checkVisibility()) return '#' + id + ' is not shown';
              const box = own.getBoundingClientRect();
              if (Math.abs(box.top + box.height / 2 - middle) > 3) return '#' + id + ' is not on the heading\'s row: ' + JSON.stringify(box);
            }
            return head.getBoundingClientRect().height > 34 ? 'The head is ' + head.getBoundingClientRect().height + ' px tall' : '';
          },
          // Each read-transcript posted after the acknowledgment of the revision whose row shows its text (or a later one).
          askedAfterAcknowledging: () => {
            const posted = window.standInPosted.map((each) => JSON.parse(each));
            const textOf = (line) => [...line.childNodes].map((node) => node.nodeName === 'RUBY' ? node.firstChild.textContent : node.textContent).join('');
            for (const [index, each] of posted.entries()) {
              if (each.type !== 'intent' || each.name !== 'read-transcript') continue;
              const line = [...document.querySelectorAll('#transcript .line')].find((one) => one.lang === each.arguments.language && textOf(one) === each.arguments.text);
              if (!line) continue;
              const row = line.closest('.entry');
              const number = Number(row.dataset.number);
              const revision = Number(row.dataset.revision);
              const acknowledged = posted.findIndex((one) => one.type === 'acknowledged' && one.number === number && one.revision >= revision);
              if (acknowledged < 0 || acknowledged > index) return 'Entry ' + number + ' revision ' + revision + ' was read before it was acknowledged';
            }
            return '';
          },
          // The strip's voiced text, awaiting its voicing, inside the strip's view (whole, or from its start when taller).
          voicedShown: () => {
            const strip = document.querySelector('.transcript-pinned-row');
            const voiced = strip.querySelector('.voiced-text');
            if (!voiced) return 'No voiced text in the strip';
            const box = strip.getBoundingClientRect();
            const own = voiced.getBoundingClientRect();
            const whole = own.height <= box.height;
            return (whole ? own.top >= box.top - 0.5 && own.bottom <= box.bottom + 0.5 : own.top < box.bottom && own.bottom > box.top)
              ? '' : 'The voiced text ' + JSON.stringify(own) + ' is out of the strip ' + JSON.stringify(box);
          },
          // A line taller than the list, with its start in the list's view and the list not at its bottom.
          tallAtStart: (id) => {
            const list = document.getElementById('transcript');
            const view = list.getBoundingClientRect();
            const own = document.getElementById(id).getBoundingClientRect();
            if (own.height <= list.clientHeight) return 'The line is ' + own.height + ' px in a ' + list.clientHeight + ' px list';
            if (own.top < view.top + list.clientTop - 0.5 || own.top > view.top + list.clientTop + list.clientHeight / 2) return 'The line\'s start is out of view: ' + JSON.stringify(own) + ' in ' + JSON.stringify(view);
            return list.scrollHeight - list.clientHeight - list.scrollTop <= 1 ? 'The list is at its bottom' : '';
          },
          noNote: () => {
            const note = document.getElementById('note');
            return note && note.checkVisibility() && note.textContent.trim() ? 'A note shows: ' + note.textContent : '';
          },
        };
        """;
}
