using System.Globalization;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A transcript entry's row in every form it takes (Session's wide and narrow panes, the dock on other views): its
/// outcome or stage and its delay on one line, beside the Copy icon when narrow and under the direction when wide, where
/// the text column keeps one edge and width through every stage (G18); its texts' edges and its height steady through the
/// revisions an utterance reaches; <c>Recognizing…</c> where the texts will be while it has neither text nor outcome,
/// never copied (G18, G19); and the Copy icon's result in place. Through the page's files in headless Edge.
/// </summary>
public sealed class TranscriptRowsPageTests
{
    // Every form a row takes from 800 × 580 up: Session wide, Session narrow, and the dock as a strip, a side column, stacked.
    // With the tallest an entry of one recognized and one translated line may be: eight whole in Session's wide pane,
    // four in its narrow one, and in the dock no taller than its rows were before they shared one outcome line.
    public static TheoryData<int, int, bool, double> Forms() => new()
    {
        { 1280, 800, false, 81 },
        { 961, 800, false, 97 },
        { 800, 580, false, 97 },
        { 1280, 800, true, 88.2 },
        { 800, 580, true, 88.2 },
        { 1100, 700, true, 88.2 },
    };

    [Theory]
    [InlineData(1280, 800, 8)]
    [InlineData(800, 580, 4)]
    public void Ten_voiced_entries_of_one_recognized_and_one_translated_line_show_that_many_whole(int width, int height, int whole)
    {
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. Enumerable.Range(1, 10).Select(number => Deliver(WindowMessages.Entry(Voiced(number)))),
            Inspect(new { whole }),
        ], """
            function inspectPage({ whole }) {
              for (const id of ['setbacks', 'headphone-test-status']) {
                if (!document.getElementById(id).hidden) throw new Error('#' + id + ' is shown above the transcript');
              }
              const transcript = document.getElementById('transcript');
              if (!transcript.closest('.view-content')) throw new Error('The transcript is not on Session');
              const rows = [...transcript.querySelectorAll('.entry')];
              for (const line of transcript.querySelectorAll('.line')) {
                if (line.getBoundingClientRect().height > parseFloat(getComputedStyle(line).lineHeight) * 1.5) {
                  throw new Error(line.id + ' wraps; the count needs one line each');
                }
              }
              const box = transcript.getBoundingClientRect();
              const shown = rows.filter(row => {
                const r = row.getBoundingClientRect();
                return r.top >= box.top - 0.5 && r.bottom <= box.bottom + 0.5;
              }).length;
              if (shown < whole) {
                throw new Error(shown + ' whole entries at ' + innerWidth + ' × ' + innerHeight + ' (rows ' +
                  rows.map(row => row.getBoundingClientRect().height).join(', ') + ' px); expected at least ' + whole);
              }
            }
            """);
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void The_outcome_and_its_delay_share_one_line_beside_copy_when_narrow_and_under_the_direction_when_wide(int width, int height, bool dock, double tallest)
    {
        TranscriptEntry[] entries =
        [
            Voiced(1) with { Outcome = UtteranceOutcome.CutShort, Delay = TimeSpan.FromMilliseconds(123_400), IsTest = true },
            Voiced(2) with { Outcome = null, Delay = TimeSpan.FromMilliseconds(12_400) },
            Voiced(3) with { Revision = 3, Outcome = null, Delay = null, IsTest = true },
            Voiced(4) with { Direction = Direction.Incoming, Delay = TimeSpan.FromMilliseconds(123_400) },
            Voiced(5),
        ];
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            .. entries.Select(entry => Deliver(WindowMessages.Entry(entry))),
            Inspect(new { tallest }),
        ], """
            function overlaps(a, b) {
              return a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5;
            }
            function inspectPage({ tallest }) {
              const rows = [...document.querySelectorAll('#transcript .entry')];
              if (rows.length !== 5) throw new Error('Expected five rows, found ' + rows.length);
              for (const row of rows) {
                const box = row.getBoundingClientRect();
                if (box.height <= 0) throw new Error(row.id + ' is not shown');
                const meta = row.querySelector('.entry-meta');
                const status = row.querySelector('.entry-status');
                const copy = row.querySelector('.entry-copy');
                const texts = row.querySelector('.entry-texts').getBoundingClientRect();
                const statusParts = [...status.children].map(part => part.getBoundingClientRect());
                const statusMiddles = statusParts.map(r => (r.top + r.bottom) / 2);
                if (Math.max(...statusMiddles) - Math.min(...statusMiddles) > 1) throw new Error(row.id + ': its outcome and delay are not one line');
                let parts;
                if (getComputedStyle(meta).display === 'contents') {
                  // Wide: the outcome and delay under the direction, Copy in a column of its own right of the texts.
                  const direction = row.querySelector('.entry-dir').getBoundingClientRect();
                  const line = status.getBoundingClientRect();
                  if (line.top < direction.bottom - 0.5 || Math.abs(line.left - direction.left) > 0.5) throw new Error(row.id + ': its outcome is not under its direction');
                  if (copy.getBoundingClientRect().left < texts.right - 0.5) throw new Error(row.id + ': Copy is not right of the texts');
                  parts = [...statusParts, copy.getBoundingClientRect()];
                } else {
                  parts = [status, copy].map(part => part.getBoundingClientRect());
                  const middles = parts.map(r => (r.top + r.bottom) / 2);
                  if (Math.max(...middles) - Math.min(...middles) > 1) throw new Error(row.id + ': its outcome line is not one line');
                  if (meta.lastElementChild !== copy) throw new Error(row.id + ': Copy is not on the line');
                }
                const others = [row.querySelector('.entry-texts'), ...row.querySelector('.entry-dir').children]
                  .map(element => element.getBoundingClientRect());
                for (const part of parts) {
                  if (part.left < box.left - 0.5 || part.right > box.right + 0.5) throw new Error(row.id + ': the line leaves its row');
                  if (others.some(other => overlaps(part, other))) throw new Error(row.id + ': the line overlaps its direction or texts');
                }
                if (box.height > tallest) throw new Error(row.id + ' is ' + box.height + ' px tall; at most ' + tallest);
              }
            }
            """);
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void Through_every_revision_the_texts_keep_their_edges_and_the_row_its_height(int width, int height, bool dock, double tallest)
    {
        List<PageStep> steps = [.. ReadySession(), .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            // An entry still being recognized keeps the dock open while the others reach their outcomes.
            Deliver(WindowMessages.Entry(new(50, 1, Direction.Outgoing, null, null, null, null)))];
        var paths = new (int Number, Direction Direction, bool IsTest, int? DelayMilliseconds, UtteranceOutcome Outcome)[]
        {
            (1, Direction.Outgoing, false, 800, UtteranceOutcome.Voiced),
            (2, Direction.Outgoing, true, 12_400, UtteranceOutcome.CutShort),
            (3, Direction.Outgoing, true, 123_400, UtteranceOutcome.Voiced),
            (4, Direction.Outgoing, false, 123_400, UtteranceOutcome.CutShort),
            (5, Direction.Outgoing, true, null, UtteranceOutcome.NotVoiced),
            (6, Direction.Incoming, false, 12_400, UtteranceOutcome.Voiced),
            // Discarded before any text, as a cancel during capture does.
            (7, Direction.Outgoing, false, null, UtteranceOutcome.NotVoiced),
        };
        foreach (var (number, direction, isTest, delay, outcome) in paths)
        {
            var begun = new TranscriptEntry(number, 1, direction, null, null, null, null, IsTest: isTest,
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);
            var recognized = begun with { Revision = 2, RecognizedText = "右に敵" };
            var translated = recognized with { Revision = 3, TranslatedText = "Enemies on the right" };
            List<(TranscriptEntry Entry, string Stage, int Lines)> revisions =
                [(begun, "Recognizing", 1), (recognized, "Translating", 1), (translated, "Waiting to be voiced", 2)];
            if (number == 7)
            {
                revisions = [(begun, "Recognizing", 1), (begun with { Revision = 2, Outcome = outcome }, "Not voiced", 1)];
            }
            else if (delay is { } milliseconds)
            {
                var voicing = translated with { Revision = 4, Delay = TimeSpan.FromMilliseconds(milliseconds) };
                revisions.Add((voicing, "Voicing", 2));
                revisions.Add((voicing with { Revision = 5, Outcome = outcome }, outcome == UtteranceOutcome.Voiced ? "Voiced" : "Cut short", 2));
            }
            else
            {
                revisions.Add((translated with { Revision = 4, Outcome = outcome }, "Not voiced", 2));
            }

            foreach (var (entry, stage, lines) in revisions)
            {
                steps.Add(Deliver(WindowMessages.Entry(entry)));
                steps.Add(Inspect(new { number, stage, lines, tallest, delay = entry.Delay?.TotalSeconds.ToString("0.0 's delay'", CultureInfo.InvariantCulture) }));
            }
        }

        RunAtCssViewport(width, height, [.. steps], """
            const edges = {};
            const heights = {};
            const copies = {};
            const delays = {};
            function inspectPage({ number, stage, lines, tallest, delay }) {
              const row = document.getElementById('entry-' + number);
              if (document.getElementById('entry-' + number + '-outcome').textContent !== stage) throw new Error('#entry-' + number + ' should show ' + stage);
              const shownDelay = document.getElementById('entry-' + number + '-delay');
              if ((shownDelay ? shownDelay.textContent : null) !== delay) throw new Error('#entry-' + number + ' delay reads ' + shownDelay?.textContent);
              const texts = row.querySelector('.entry-texts').getBoundingClientRect();
              const edge = texts.left + ',' + texts.right;
              edges[number] ??= edge;
              if (edges[number] !== edge) throw new Error('At ' + stage + ' #entry-' + number + ' texts moved from ' + edges[number] + ' to ' + edge);
              const key = number + ':' + lines;
              const height = row.getBoundingClientRect().height;
              heights[key] ??= height;
              if (heights[key] !== height) throw new Error('At ' + stage + ' #entry-' + number + ' changed height from ' + heights[key] + ' to ' + height);
              // The Copy target and a delay already shown stay where they are while the stage or outcome beside them changes.
              const rowBox = row.getBoundingClientRect();
              const copyBox = document.getElementById('entry-' + number + '-copy').getBoundingClientRect();
              const copy = (copyBox.x - rowBox.x) + ',' + (copyBox.y - rowBox.y);
              copies[number] ??= copy;
              if (copies[number] !== copy) throw new Error('At ' + stage + ' #entry-' + number + ' Copy moved in its row from ' + copies[number] + ' to ' + copy);
              if (shownDelay) {
                const at = shownDelay.getBoundingClientRect().x - rowBox.x;
                delays[number] ??= at;
                if (delays[number] !== at) throw new Error('At ' + stage + ' #entry-' + number + ' the delay moved from ' + delays[number] + ' to ' + at);
              }
              if (lines === 2 && height > tallest) throw new Error('#entry-' + number + ' is ' + height + ' px tall; at most ' + tallest);
            }
            """);
    }

    [Fact]
    public void Recognizing_shows_only_where_an_entry_has_neither_text_nor_outcome_and_is_never_copied()
    {
        var begun = new TranscriptEntry(1, 1, Direction.Outgoing, null, null, null, null,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);
        var noSpeech = new TranscriptEntry(2, 2, Direction.Outgoing, null, null, UtteranceOutcome.Failed,
            new StepFailure(FailureCause.NoSpeech, "No speech was heard."));
        var discarded = new TranscriptEntry(3, 2, Direction.Outgoing, null, null, UtteranceOutcome.NotVoiced, null);
        var test = new TranscriptEntry(4, 1, Direction.Outgoing, null, null, null, null, IsTest: true);

        var page = RunAtCssViewport(1280, 800, [
            Deliver(WindowMessages.Entry(begun)),
            Deliver(WindowMessages.Entry(noSpeech)),
            Deliver(WindowMessages.Entry(discarded)),
            Deliver(WindowMessages.Entry(test)),
            Click("entry-1-copy"),
            Click("copy-transcript"),
            Click("copy-transcript-as-shown"),
            Inspect(new { waiting = new[] { 1, 4 }, none = new[] { 2, 3 } }),
            Deliver(WindowMessages.Entry(begun with { Revision = 2, RecognizedText = "右に敵" })),
            Inspect(new { waiting = new[] { 4 }, none = new[] { 1, 2, 3 } }),
            Deliver(WindowMessages.Entry(test with { Revision = 2, Outcome = UtteranceOutcome.NotVoiced })),
            Inspect(new { waiting = Array.Empty<int>(), none = new[] { 1, 2, 3, 4 } }),
        ], """
            function inspectPage({ waiting, none }) {
              for (const number of waiting) {
                const placeholder = document.getElementById('entry-' + number + '-placeholder');
                if (!placeholder || placeholder.textContent !== 'Recognizing…') throw new Error('#entry-' + number + ' lacks Recognizing…');
                if (placeholder.closest('.line') || document.querySelector('#entry-' + number + ' .line')) throw new Error('#entry-' + number + ' shows Recognizing… as a text');
                if (!placeholder.closest('.entry-texts')) throw new Error('Recognizing… is not where the texts will be');
              }
              for (const number of none) {
                if (document.getElementById('entry-' + number + '-placeholder')) throw new Error('#entry-' + number + ' still says Recognizing…');
              }
            }
            """);

        Assert.Equal(
        [
            "Outgoing\nRecognizing",
            "Outgoing\nRecognizing\n\nOutgoing\nNo speech: No speech was heard.\nFailed\n\nOutgoing\nNot voiced\n\nOutgoing · Test\nRecognizing",
        ], page.Clipboard);
        Assert.Equal("Test", page.TextOf("entry-4-test"));
    }

    [Theory]
    [InlineData(1280, 800, false, false)]
    [InlineData(1280, 800, false, true)]
    [InlineData(800, 580, false, false)]
    [InlineData(800, 580, true, true)]
    public void The_copy_icon_says_its_result_in_place_and_returns_to_rest(int width, int height, bool dock, bool refuse)
    {
        // An entry with no text yet still has its Copy, which copies its direction and stage.
        var begun = new TranscriptEntry(1, 1, Direction.Outgoing, null, null, null, null);
        RunAtCssViewport(width, height, [
            .. ReadySession(),
            .. dock ? [Click("nav-profiles")] : Array.Empty<PageStep>(),
            Deliver(WindowMessages.Entry(begun)),
            InstallPageTimers(),
            IconRendered("#entry-1-copy .icon"),
            Inspect(new { state = "rest" }),
            .. refuse ? [RefuseClipboard()] : Array.Empty<PageStep>(),
            Click("entry-1-copy"),
            Inspect(new { state = refuse ? "refused" : "copied" }),
            AdvancePageTimers(1500),
            Inspect(new { state = refuse ? "refused" : "rest" }),
            Click("copy-transcript"),
            Click("copy-transcript-as-shown"),
            Inspect(new { state = "pane" }),
        ], """
            let restIcon;
            let before;
            function boxes() {
              return ['entry-1-copy', 'entry-1-outcome', 'entry-1-placeholder', 'copy-transcript']
                .map(id => { const r = document.getElementById(id).getBoundingClientRect(); return [r.x, r.y, r.width, r.height].join(','); })
                .join(' | ');
            }
            function inspectPage({ state }) {
              const copy = document.getElementById('entry-1-copy');
              const icon = copy.querySelector('.icon');
              const mask = getComputedStyle(icon).webkitMaskImage;
              if (state === 'pane') {
                const pane = document.getElementById('copy-transcript');
                if (!['Copied', 'Nothing was copied.'].includes(pane.innerText.trim())) throw new Error('The transcript\'s Copy lost its words: ' + pane.innerText);
                return;
              }
              const name = copy.getAttribute('aria-label');
              if (state === 'rest') {
                const box = copy.getBoundingClientRect();
                if (box.width < 20 || box.height < 20) throw new Error('Copy is not visible at rest');
                if (copy.disabled || copy.tagName !== 'BUTTON' || copy.textContent.trim() !== '') throw new Error('Copy should be an enabled icon button');
                if (name !== 'Copy this entry' || copy.title !== 'Copy this entry') throw new Error('Copy at rest is named ' + name + ' / ' + copy.title);
                if (getComputedStyle(copy).opacity !== '1' || getComputedStyle(icon).opacity !== '1') throw new Error('Copy is dimmed');
                copy.focus();
                if (document.activeElement !== copy) throw new Error('Copy cannot take focus');
                restIcon ??= mask;
                if (mask !== restIcon) throw new Error('Copy kept its result icon');
                before ??= boxes();
              } else if (state === 'copied') {
                if (name !== 'Copy this entry. Copied' || copy.title !== 'Copied' || !copy.classList.contains('is-copied')) throw new Error('Copied is not said: ' + name + ' / ' + copy.title);
                if (mask === restIcon) throw new Error('The icon does not show the copy');
              } else {
                const reason = 'Windows did not let TranslationPortal use the clipboard.';
                if (name !== 'Copy this entry. Nothing was copied. ' + reason || copy.title !== reason || !copy.classList.contains('is-error')) throw new Error('The failure is not said: ' + name + ' / ' + copy.title);
                if (mask === restIcon) throw new Error('The icon does not show the failure');
              }
              if (boxes() !== before) throw new Error('The result moved something: ' + before + ' to ' + boxes());
            }
            """);
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void The_wide_rows_text_column_keeps_its_edge_and_width_through_every_stage_and_outcome(ThemeChoice theme)
    {
        // The widest each first-column line gets: a test's mark beside the direction, Cut short beside a three-digit delay.
        var begun = new TranscriptEntry(1, 1, Direction.Outgoing, null, null, null, null, IsTest: true,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);
        var recognized = begun with { Revision = 2, RecognizedText = "右に敵が二人いる、気をつけて" };
        // Long enough to wrap past the first column's two lines.
        var translated = recognized with { Revision = 3, TranslatedText = "Two enemies on the right, watch out, one is behind the rock near the bridge and the other is climbing the tower by the river, so stay low and wait for me" };
        var voicing = translated with { Revision = 4, Delay = TimeSpan.FromMilliseconds(123_400) };
        (TranscriptEntry Entry, string Stage)[] revisions =
        [
            (begun, "Recognizing"), (recognized, "Translating"), (translated, "Waiting to be voiced"), (voicing, "Voicing"),
            (voicing with { Revision = 5, Outcome = UtteranceOutcome.Voiced }, "Voiced"),
            (voicing with { Revision = 5, Outcome = UtteranceOutcome.CutShort }, "Cut short"),
            (translated with { Revision = 5, Outcome = UtteranceOutcome.NotVoiced }, "Not voiced"),
            (recognized with { Revision = 5, Direction = Direction.Incoming, Outcome = UtteranceOutcome.Heard }, "Heard"),
            (recognized with { Revision = 5, Outcome = UtteranceOutcome.Failed, Failure = new StepFailure(FailureCause.EngineError, "The local engine stopped.") }, "Failed"),
        ];
        // Each outcome is its own run of the same entry, so every revision is a later one.
        foreach (var (entry, stage) in revisions.Skip(4))
        {
            List<PageStep> steps = [.. ReadySession(theme)];
            foreach (var (each, eachStage) in revisions.Take(4).Append((entry, stage)))
            {
                steps.Add(Deliver(WindowMessages.Entry(each)));
                steps.Add(Inspect(new { stage = eachStage }));
                steps.Add(NoHorizontalOverflow());
            }

            RunAtCssViewport(1280, 800, [.. steps], """
                let edge;
                function inspectPage({ stage }) {
                  if (document.getElementById('entry-1-outcome').textContent !== stage) throw new Error('#entry-1 should show ' + stage);
                  const row = document.getElementById('entry-1');
                  if (getComputedStyle(row.querySelector('.entry-meta')).display !== 'contents') throw new Error('The row is not in its wide form');
                  const texts = row.querySelector('.entry-texts').getBoundingClientRect();
                  const now = texts.left + ',' + texts.width;
                  edge ??= now;
                  if (now !== edge) throw new Error('At ' + stage + ' the text column moved from ' + edge + ' to ' + now);
                  if (texts.width < 470) throw new Error('The text column is ' + texts.width + ' px wide');
                  const status = row.querySelector('.entry-status');
                  const direction = row.querySelector('.entry-dir');
                  if (status.getBoundingClientRect().top - direction.getBoundingClientRect().bottom > 4.5) throw new Error('At ' + stage + ' the outcome drifts below the direction');
                  for (const part of [status, direction]) {
                    if (part.scrollWidth > part.clientWidth + 0.5 || part.getBoundingClientRect().right > texts.left) throw new Error('At ' + stage + ' the first column overflows into the texts');
                  }
                  const middles = [...status.children].map(part => { const box = part.getBoundingClientRect(); return (box.top + box.bottom) / 2; });
                  if (Math.max(...middles) - Math.min(...middles) > 1 || status.getBoundingClientRect().height > 22.5) throw new Error('At ' + stage + ' the outcome line wraps');
                  const transcript = document.getElementById('transcript');
                  if (transcript.scrollWidth > transcript.clientWidth) throw new Error('The transcript scrolls sideways');
                }
                """);
        }
    }

    private static PageStep[] ReadySession(ThemeChoice theme = ThemeChoice.MatchWindows)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        if (theme != ThemeChoice.MatchWindows)
        {
            Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        }

        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private static TranscriptEntry Voiced(int number) => new(
        number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null,
        TimeSpan.FromMilliseconds(1234), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);
}
