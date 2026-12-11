using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Copying the transcript, or one entry, to the clipboard as text (G18). An entry's Copy copies its plain texts, through
/// a menu naming its languages when it has more than one line; the transcript's Copy offers the whole run, each language
/// alone, and the run as shown: each entry's direction, texts as far as they exist, cause, outcome or progress, delay and
/// test mark, and nothing else. A voiced entry's translated text is exactly what was voiced. Through the page's files in
/// headless Edge, the composed app supplying the voiced entry. The menus' choices by language are in
/// <see cref="TranscriptCopyMenuPageTests"/>.
/// </summary>
public sealed class TranscriptCopyPageTests
{
    private static readonly StepFailure Unreachable = new(FailureCause.ProviderUnreachable, "Gemini could not be reached.");

    // One entry of each kind the transcript shows, as the host sends it, with the text it copies as shown and its plain
    // lines, which its own Copy gives: at once for one line, through Both lines for more.
    internal static readonly (TranscriptEntry Entry, string AsShown, string Plain)[] Kinds =
    [
        (Stamped(new(1, 3, Direction.Outgoing, "一つ目", "The first", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(1234))),
            "Outgoing\nRecognized: 一つ目\nTranslated: The first\nVoiced · 1.2 s delay", "一つ目\nThe first"),
        (Stamped(new(2, 3, Direction.Outgoing, "二つ目", "The second", UtteranceOutcome.CutShort, null, TimeSpan.FromMilliseconds(800))),
            "Outgoing\nRecognized: 二つ目\nTranslated: The second\nCut short · 0.8 s delay", "二つ目\nThe second"),
        (Stamped(new(3, 2, Direction.Outgoing, "三つ目", "The third", UtteranceOutcome.NotVoiced, null)),
            "Outgoing\nRecognized: 三つ目\nTranslated: The third\nNot voiced", "三つ目\nThe third"),
        (Stamped(new(4, 2, Direction.Outgoing, "四つ目", null, UtteranceOutcome.Failed, Unreachable)),
            "Outgoing\nRecognized: 四つ目\nProvider unreachable: Gemini could not be reached.\nFailed", "四つ目\nGemini could not be reached."),
        (Stamped(new(5, 1, Direction.Outgoing, null, null, UtteranceOutcome.Failed, new StepFailure(FailureCause.NoSpeech, "No speech was heard."))),
            "Outgoing\nNo speech: No speech was heard.\nFailed", "No speech was heard."),
        (Stamped(new(6, 1, Direction.Outgoing, null, null, null, null)),
            "Outgoing\nRecognizing", "Outgoing\nRecognizing"),
        (Stamped(new(7, 1, Direction.Outgoing, "七つ目", null, null, null)),
            "Outgoing\nRecognized: 七つ目\nTranslating", "七つ目"),
        (Stamped(new(8, 2, Direction.Outgoing, "八つ目", "The eighth", null, null)),
            "Outgoing\nRecognized: 八つ目\nTranslated: The eighth\nWaiting to be voiced", "八つ目\nThe eighth"),
        (Stamped(new(9, 3, Direction.Outgoing, "九つ目", "The ninth", null, null, TimeSpan.FromMilliseconds(2050))),
            "Outgoing\nRecognized: 九つ目\nTranslated: The ninth\nVoicing · 2.0 s delay", "九つ目\nThe ninth"),
        (Stamped(new(10, 3, Direction.Outgoing, "テスト", "A test", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900), IsTest: true)),
            "Outgoing · Test\nRecognized: テスト\nTranslated: A test\nVoiced · 0.9 s delay", "テスト\nA test"),
        // Why it was not voiced follows its outcome as shown, and is no text of the entry's.
        (Stamped(new(11, 2, Direction.Outgoing, "十一", "The eleventh", UtteranceOutcome.NotVoiced, null, WhyNotVoiced: NotVoicedReason.Cancelled)),
            "Outgoing\nRecognized: 十一\nTranslated: The eleventh\nNot voiced · Cancelled", "十一\nThe eleventh"),
    ];

    [Fact]
    public void Each_entry_copies_its_plain_text_and_says_so_on_its_button()
    {
        foreach (var (entry, _, plain) in Kinds)
        {
            var copy = $"entry-{entry.Number}-copy";
            PageStep[] choose = plain.Contains('\n', StringComparison.Ordinal) && entry.RecognizedText is not null
                ? [Click(copy), Click(copy + "-both")]
                : [Click(copy)];
            var page = RunAtCssViewport(1280, 800, [
                Deliver(WindowMessages.Entry(entry)),
                InstallPageTimers(),
                .. choose,
                Inspect(new { id = copy, label = "Copied" }),
                AdvancePageTimers(CopiedShows),
                Inspect(new { id = copy, label = "Copy" }),
            ], InspectLabel);

            Assert.Equal([plain], page.Clipboard);
        }
    }

    [Fact]
    public void The_run_as_shown_holds_every_entry_in_order_at_its_latest_revision()
    {
        var empty = Run();
        Assert.True(empty.IsDisabled("copy-transcript"));

        // Out of order, with an earlier revision of the first entry delivered before its latest.
        var first = Kinds[0].Entry;
        List<PageStep> steps = [Deliver(WindowMessages.Entry(first with { Revision = 1, TranslatedText = null, Outcome = null, Delay = null }))];
        steps.AddRange(Kinds.Skip(1).Reverse().Select(kind => Deliver(WindowMessages.Entry(kind.Entry))));
        steps.Add(Deliver(WindowMessages.Entry(first)));
        // An earlier revision arriving after the latest changes neither what is shown nor what is copied.
        steps.Add(Deliver(WindowMessages.Entry(first with { Revision = 2, Outcome = null, Delay = null })));
        steps.Add(InstallPageTimers());
        steps.Add(Click("entry-1-copy"));
        steps.Add(Click("entry-1-copy-both"));
        steps.Add(Click("copy-transcript"));
        steps.Add(Click("copy-transcript-as-shown"));
        steps.Add(Inspect(new { id = "copy-transcript", label = "Copied" }));
        steps.Add(AdvancePageTimers(CopiedShows));
        steps.Add(Inspect(new { id = "copy-transcript", label = "Copy" }));
        steps.Add(Click("copy-transcript"));
        steps.Add(Click("copy-transcript-whole"));

        var page = RunAtCssViewport(1280, 800, [.. steps], InspectLabel);

        Assert.False(page.IsDisabled("copy-transcript"));
        Assert.Equal(
            [
                Kinds[0].Plain,
                string.Join("\n\n", Kinds.Select(kind => kind.AsShown)),
                // The whole run in plain lines leaves out the entry still being recognized, which has no text.
                string.Join("\n\n", Kinds.Where(kind => kind.Entry.Number != 6).Select(kind => kind.Plain)),
            ],
            page.Clipboard);
    }

    [Fact]
    public void A_revision_arriving_while_its_copy_control_has_focus_keeps_the_focus_there()
    {
        var page = Run(
            Deliver(WindowMessages.Entry(Kinds[6].Entry)),
            PressKey("entry-7-copy", "Shift"),
            Deliver(WindowMessages.Entry(Kinds[7].Entry with { Number = 7 })));

        Assert.Equal("entry-7-copy", page.FocusedId);
        Assert.Equal("Waiting to be voiced", page.TextOf("entry-7-outcome"));
    }

    [Fact]
    public void A_voiced_entrys_copied_translation_is_exactly_the_string_given_to_synthesize()
    {
        const string recognized = "  右に敵が二人いる、気をつけて 🎯 ";
        const string translated = " <b>5 < 6 & \"7\"</b>\n二人  😀 ";
        using var rig = new AppRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        rig.Hold();
        rig.Steps.EndRecognize(recognized);
        rig.Steps.EndTranslate(translated);
        var synthesized = rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
        var page = Run([.. rig.Sent.Select(Deliver), Click("entry-1-copy"), Click("entry-1-copy-en"),
            Click("copy-transcript"), Click("copy-transcript-only-en"), Click("copy-transcript"), Click("copy-transcript-as-shown")]);

        Assert.Equal(3, page.Clipboard.Count);
        Assert.Equal(synthesized.Text, page.Clipboard[0]);
        // One line per entry: a text the engine broke over lines is joined into one there.
        Assert.Equal(System.Text.RegularExpressions.Regex.Replace(synthesized.Text.Trim(), @"\s*[\r\n]+\s*", " "), page.Clipboard[1]);
        Assert.DoesNotContain("\n", page.Clipboard[1], StringComparison.Ordinal);
        var delay = (long)rig.Entry(1)["delayMilliseconds"]! / 1000.0;
        Assert.Equal(
            $"Outgoing\nRecognized: {recognized}\nTranslated: {synthesized.Text}\nVoiced · {delay.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s delay",
            page.Clipboard[2]);
    }

    [Fact]
    public void A_refused_clipboard_says_nothing_was_copied()
    {
        var page = Run(Deliver(WindowMessages.Entry(Kinds[0].Entry)), RefuseClipboard(), Click("entry-1-copy"), Click("entry-1-copy-both"));

        Assert.Empty(page.Clipboard);
        // An entry's Copy is an icon: its accessible name and title say the result, and its icon changes (is-error).
        Assert.Contains("aria-label=\"Copy this entry. Nothing was copied. Windows did not let TranslationPortal use the clipboard.\"", page.Dom, StringComparison.Ordinal);
        Assert.Contains("entry-copy is-error", page.Dom, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Clipboard_results_stay_on_the_clicked_button_across_a_revision_without_moving_neighbors(bool dock, bool refuse)
    {
        var first = Kinds[6];
        var revised = Kinds[7].Entry with { Number = first.Entry.Number };
        var voicing = revised with { Revision = 3, Delay = TimeSpan.FromSeconds(1) };
        const string entryCopy = "entry-7-copy";
        var result = refuse ? "Nothing was copied." : "Copied";
        PageStep[] navigation = dock ? [Click("nav-profiles")] : [];
        var page = RunAtCssViewport(800, 580, [
            .. navigation,
            Deliver(WindowMessages.Entry(first.Entry)),
            Inspect(new { clipboard = true }),
            PressKey(entryCopy, "Enter"),
            Deliver(WindowMessages.Entry(revised)),
            Inspect(new { button = entryCopy, neighbor = "#entry-7-outcome" }),
            Inspect(new { button = entryCopy, result, refuse }),
            PressKey("copy-transcript", "Enter"),
            PressKey("copy-transcript-as-shown", "Enter"),
            Deliver(WindowMessages.Entry(voicing)),
            Inspect(new { button = "copy-transcript", neighbor = dock ? "#dock-open-session" : ".pane-head h1" }),
            Inspect(new { button = "copy-transcript", result, refuse }),
            FitsWithoutClipping("#copy-transcript, #entry-7-copy"),
            Inspect(new { feedback = result, entryCopy, resetSuccess = !refuse }),
        ], InspectCopy);

        Assert.Equal(3, page.Posted.Count(message => message.Contains("\"acknowledged\"", StringComparison.Ordinal)));
        var translated = page.AcknowledgmentIndex(revised.Number, revised.Revision);
        var voicingAck = page.AcknowledgmentIndex(voicing.Number, voicing.Revision);
        Assert.True(page.AcknowledgmentIndex(first.Entry.Number, first.Entry.Revision) < translated);
        Assert.True(translated < voicingAck);
        Assert.Contains(revised.TranslatedText!, page.ShownWhenPosted[translated], StringComparison.Ordinal);
        Assert.True(page.TranslationVisibleWhenPosted[translated]);
        Assert.True(page.TranslationVisibleWhenPosted[voicingAck]);
        Assert.Equal(refuse ? [] : [first.Plain, Kinds[7].AsShown], page.Clipboard);
        Assert.Equal("copy-transcript", page.FocusedId);
        Assert.Equal(!dock, page.IsHidden("live-transcript-dock"));
        Assert.False(page.Has("copy-feedback"));
    }

    [Theory]
    [InlineData(false, 1280, 800)]
    [InlineData(false, 961, 800)]
    [InlineData(true, 800, 580)]
    public void Recognized_and_translated_text_have_the_same_width_while_waiting_voicing_and_voiced(bool dock, int width, int height)
    {
        var voiced = Kinds[0].Entry with { Revision = 5 };
        var waiting = voiced with { Revision = 3, Outcome = null, Delay = null };
        var voicing = voiced with { Revision = 4, Outcome = null };
        PageStep[] navigation = dock ? [Click("nav-profiles")] : [];
        RunAtCssViewport(width, height, [
            .. navigation,
            Deliver(WindowMessages.Entry(waiting with { Revision = 1, RecognizedText = null, TranslatedText = null })),
            Inspect(new { stage = "Recognizing" }),
            Deliver(WindowMessages.Entry(waiting with { Revision = 2, TranslatedText = null })),
            Inspect(new { stage = "Translating" }),
            Deliver(WindowMessages.Entry(waiting)),
            // Keep the dock open after the first entry reaches its terminal outcome.
            Deliver(WindowMessages.Entry(Kinds[6].Entry)),
            Inspect(new { stage = "Waiting to be voiced" }),
            Deliver(WindowMessages.Entry(voicing)),
            Inspect(new { stage = "Voicing" }),
            Deliver(WindowMessages.Entry(voiced)),
            Inspect(new { stage = "Voiced" }),
        ], """
            let initialWidth;
            function inspectPage({ stage }) {
              if (document.getElementById('entry-1-outcome').textContent !== stage) {
                throw new Error('Expected the entry to show ' + stage);
              }
              const texts = document.querySelector('#entry-1 .entry-texts');
              const width = texts.getBoundingClientRect().width;
              initialWidth ??= width;
              if (width < 200 || width !== initialWidth || [...texts.querySelectorAll('.line')].some(
                  line => line.getBoundingClientRect().width !== initialWidth)) {
                throw new Error(stage + ' changed the text column from ' + initialWidth + ' to ' + width + ' CSS px');
              }
            }
            """);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Headphone_test_starts_with_existing_history_and_cancel_is_reachable_in_its_current_view(bool dock)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var ready = Deliver(rig.View.ToJsonString());
        Assert.True((bool)rig.PageAsks(1, "start-headphone-test")["accepted"]!);
        // A test hold being captured: something a cancel can stop (G12).
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(200));
        var active = Deliver(rig.View.ToJsonString());
        var entry = Deliver(WindowMessages.Entry(Kinds[7].Entry));
        PageStep[] navigation = dock ? [Click("nav-profiles")] : [];
        var page = RunAtCssViewport(800, 580, [
            ready, .. navigation, entry, Inspect(new { header = true }),
            RevealNearest("headphone-test-switch"), Click("headphone-test-switch"),
            active, RevealNearest("cancel"),
            Inspect(new { cancelLocation = dock ? "#live-transcript-dock .pane-head" : ".side-card.out" }),
            Click("cancel"),
        ], """
            function inspectPage({ header, cancelLocation }) {
              if (header) {
                const head = document.querySelector('.pane-head');
                const title = head.querySelector('h1').getBoundingClientRect();
                for (const button of head.querySelectorAll('button:not([hidden])')) {
                  const box = button.getBoundingClientRect();
                  if (box.top >= title.bottom || box.bottom <= title.top) {
                    throw new Error(button.id + ' wraps to another transcript header row');
                  }
                }
                return;
              }
              const cancel = document.getElementById('cancel');
              if (cancel.disabled || !cancel.closest(cancelLocation)) {
                throw new Error('Expected enabled Cancel inside ' + cancelLocation);
              }
            }
            """);

        Assert.True(page.IsShown("headphone-test-status"));
        Assert.Equal(["start-headphone-test", "cancel"], page.Posted
            .Select(message => JsonNode.Parse(message)!)
            .Where(message => (string?)message["type"] == "intent")
            .Select(message => (string?)message["name"]));
    }

    // How long a copy's result shows on its button before the button says Copy again.
    internal const int CopiedShows = 1500;

    private static TranscriptEntry Stamped(TranscriptEntry entry) =>
        entry with { RecognizedLanguage = Language.Japanese, TranslatedLanguage = Language.English };

    // What a copy button says: the transcript's Copy in its label; an entry's Copy, an icon, in its accessible name, whose
    // result also changes its icon (is-copied, is-error).
    internal const string SaidByCopy = """
        function said(button) {
          if (button.querySelector('span')) return button.innerText.trim();
          const name = button.getAttribute('aria-label');
          const action = button.dataset.copyAction;
          if (name === action) {
            if (button.matches('.is-copied, .is-error')) throw new Error(button.id + ' kept its result icon');
            return 'Copy';
          }
          const words = name.slice(action.length + 2);
          const result = words.startsWith('Nothing was copied.') ? 'Nothing was copied.' : words;
          if (!button.classList.contains(result === 'Copied' ? 'is-copied' : 'is-error')) throw new Error(button.id + ' icon does not show ' + result);
          return result;
        }
        """;

    // The copy button's label at this step of the run, not as the final page has it once its timer may have ended.
    internal const string InspectLabel = SaidByCopy + """
        function inspectPage({ id, label }) {
          const words = said(document.getElementById(id));
          if (words !== label) throw new Error('#' + id + ' says "' + words + '", expected "' + label + '"');
        }
        """;

    private const string InspectCopy = SaidByCopy + """
        let pending;
        let before;
        const timers = [];
        function bounds(element) {
          const { x, y, width, height } = element.getBoundingClientRect();
          if (width <= 0 || height <= 0) {
            throw new Error('Missing layout box for ' + (element.id || element.tagName));
          }
          return [x, y, width, height];
        }
        function inspectPage({ clipboard, button, neighbor, result, refuse, feedback, entryCopy, resetSuccess }) {
          if (clipboard) {
            window.setTimeout = callback => timers.push(callback);
            navigator.clipboard.writeText = text => ({
              then(resolve, reject) {
                if (pending) {
                  throw new Error('Previous clipboard write is still pending');
                }
                pending = failed => {
                  if (failed) {
                    reject(new Error('Clipboard access refused'));
                  } else {
                    window.standInClipboard.push(text);
                    resolve();
                  }
                };
              }
            });
            return;
          }
          if (feedback) {
            const buttons = [document.getElementById(entryCopy), document.getElementById('copy-transcript')];
            if (buttons.some(b => said(b) !== feedback)) {
              throw new Error('A later revision erased the clipboard result');
            }
            if (resetSuccess) {
              timers.forEach(callback => callback());
              if (buttons.some(b => said(b) !== 'Copy')) throw new Error('Copy action label did not return');
            }
            return;
          }
          const target = document.getElementById(button);
          if (document.activeElement !== target) {
            throw new Error(button + ' lost keyboard focus');
          }
          if (neighbor) {
            const sibling = document.querySelector(neighbor);
            before = { sibling, bounds: [...bounds(target), ...bounds(sibling)] };
            return;
          }
          pending(refuse);
          pending = null;
          if (said(target) !== result || document.activeElement !== target) {
            throw new Error('Expected focused ' + button + ' to say ' + result + ', found ' + said(target));
          }
          if (!target.getAttribute('aria-label').includes(result) || (refuse && !target.title.includes('clipboard'))) {
            throw new Error(button + ' lacks accessible feedback');
          }
          const after = [...bounds(target), ...bounds(before.sibling)];
          if (after.some((value, i) => value !== before.bounds[i])) {
            throw new Error(button + ' or its neighbor moved from ' + before.bounds + ' to ' + after + ' CSS px');
          }
        }
        """;
}
