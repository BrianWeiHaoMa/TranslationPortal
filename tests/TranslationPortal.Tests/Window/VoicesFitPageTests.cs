using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Voices view with every voice an engine offers (P3: 28 English, 5 Japanese and 8 Mandarin voices; P4: 30 for each)
/// in the pane's one scroller, at the smallest and the usual window, with and without the transcript dock: every voice
/// can be chosen and sampled (G7, G29), and Used now is reachable without passing every voice.
/// </summary>
public sealed class VoicesFitPageTests
{
    public static TheoryData<int, int, bool, int, int, int> Cases()
    {
        var cases = new TheoryData<int, int, bool, int, int, int>();
        foreach (var (width, height) in new[] { (800, 580), (1280, 800) })
        {
            foreach (var docked in new[] { false, true })
            {
                cases.Add(width, height, docked, 28, 5, 8);
                cases.Add(width, height, docked, 30, 30, 30);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_voice_is_reachable_in_one_scroll_and_samples_without_choosing(
        int width, int height, bool docked, int english, int japanese, int mandarin)
    {
        var engine = new ScriptedEngine(EngineName.Gemini)
        {
            VoiceCounts = new Dictionary<Language, int>
            {
                [Language.English] = english,
                [Language.Japanese] = japanese,
                [Language.MandarinChinese] = mandarin,
            },
        };
        engine.SetReady(true);
        using var app = new AppRig(gemini: engine);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
            app.Settle();
        }

        List<PageStep> steps = [.. app.Sent.Select(Deliver)];
        if (docked)
        {
            steps.Add(Deliver(WindowMessages.Entry(new TranscriptEntry(1, 1, Direction.Outgoing, "次は左です。", "Take the next left.",
                UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(220)))));
        }

        steps.AddRange([Click("nav-settings"), Click("nav-voices"), Inspect(new { docked, counts = new[] { english, japanese, mandarin } })]);
        var page = RunAtCssViewport(width, height, [.. steps], Inspection);

        var asked = page.Posted.Select(text => JsonNode.Parse(text)!).Where(message => (string?)message["type"] == "intent").ToList();
        Assert.DoesNotContain(asked, intent => (string?)intent["name"] == VoiceMessages.ChooseVoiceName);
        var samples = asked.Where(intent => (string?)intent["name"] == "sample-voice")
            .Select(intent => ((string?)intent["arguments"]!["engine"], (string?)intent["arguments"]!["language"], (string?)intent["arguments"]!["voice"]))
            .ToList();
        var listed = new[] { ("en", english), ("ja", japanese), ("zh", mandarin) }
            .SelectMany(language => Enumerable.Range(1, language.Item2).Select(number =>
                ((string?)"gemini", (string?)language.Item1, (string?)$"{language.Item1}-voice-{number}")))
            .ToList();
        Assert.Equal(listed, samples);
    }

    private const string Inspection = """
        function inspectPage({ docked, counts }) {
          const issues = [];
          const tolerance = 1;
          const pane = document.getElementById('voices-view');
          const scroller = pane.querySelector(':scope > .page');
          const dock = document.getElementById('live-transcript-dock');
          if (isRenderedVisible(dock) !== docked) issues.push('the dock is ' + (docked ? 'absent' : 'present'));

          const scrolling = [pane, ...pane.querySelectorAll('*')].filter((element) =>
            ['auto', 'scroll'].includes(getComputedStyle(element).overflowY) && element.scrollHeight > element.clientHeight + tolerance);
          if (scrolling.length !== 1 || scrolling[0] !== scroller) {
            issues.push('scrolling elements: ' + scrolling.map((element) => element.id || element.className).join(', '));
          }
          const page = scroller.getBoundingClientRect();
          if (docked) {
            const panel = pane.getBoundingClientRect();
            const strip = dock.getBoundingClientRect();
            if (!(panel.right <= strip.left + tolerance || panel.bottom <= strip.top + tolerance)) issues.push('the panel and the dock overlap');
          }

          const lists = [...pane.querySelectorAll('.voice-list')];
          const shown = lists.map((list) => list.querySelectorAll('.voice-row').length);
          if (JSON.stringify(shown) !== JSON.stringify(counts)) issues.push('rows ' + JSON.stringify(shown));
          for (const list of lists) {
            const card = list.closest('.card').getBoundingClientRect();
            const rows = [...list.querySelectorAll('.voice-row')];
            const boxes = rows.map((row) => row.getBoundingClientRect());
            boxes.forEach((box, index) => {
              if (box.left < card.left - tolerance || box.right > card.right + tolerance) issues.push(rows[index].textContent + ' leaves its card');
              for (const control of rows[index].querySelectorAll('.voice-description, .voice-use, .voice-sample')) {
                const inner = control.getBoundingClientRect();
                if (inner.left < box.left - tolerance || inner.right > box.right + tolerance || inner.top < box.top - tolerance
                  || inner.bottom > box.bottom + tolerance || control.scrollWidth > control.clientWidth + tolerance) {
                  issues.push(rows[index].textContent + ': ' + control.className + ' is clipped');
                }
              }
              for (let other = index + 1; other < boxes.length; other++) {
                const next = boxes[other];
                if (Math.min(box.right, next.right) - Math.max(box.left, next.left) > tolerance
                  && Math.min(box.bottom, next.bottom) - Math.max(box.top, next.top) > tolerance) {
                  issues.push(rows[index].textContent + ' overlaps ' + rows[other].textContent);
                }
              }
            });
          }

          // Used now begins no lower than the first language card in the one scroller, beside it or above it.
          const usedNow = document.getElementById('voices-used-now').getBoundingClientRect();
          const firstCard = pane.querySelector('.voice-language').getBoundingClientRect();
          if (usedNow.top > firstCard.top + tolerance) issues.push('Used now starts below the first language card');

          const saved = scroller.scrollTop;
          for (const control of pane.querySelectorAll('.voice-use, .voice-sample')) {
            const before = control.getBoundingClientRect();
            scroller.scrollTop += (before.top + before.bottom) / 2 - (page.top + scroller.clientHeight / 2);
            const box = control.getBoundingClientRect();
            const hit = document.elementFromPoint((box.left + box.right) / 2, (box.top + box.bottom) / 2);
            if (!control.contains(hit)) issues.push(control.id + ' cannot be reached');
            if (box.top < page.top - tolerance || box.bottom > page.top + scroller.clientHeight + tolerance) issues.push(control.id + ' is cut by the pane');
          }
          scroller.scrollTop = saved;

          // Every voice but the one in use can be chosen by pointer and keyboard.
          for (const use of pane.querySelectorAll('.voice-use')) {
            const inUse = use.getAttribute('aria-pressed') === 'true';
            use.focus();
            if (!inUse && (use.disabled || document.activeElement !== use)) issues.push(use.id + ' cannot be chosen');
          }

          // Every listed voice has its own enabled, focusable Sample; pressing each one asks only for its sample.
          for (const sample of pane.querySelectorAll('.voice-sample')) {
            sample.focus();
            if (sample.disabled || document.activeElement !== sample) issues.push(sample.id + ' cannot take focus');
            sample.click();
          }
          if (issues.length) throw new Error(issues.join('\n'));
        }
        """;
}
