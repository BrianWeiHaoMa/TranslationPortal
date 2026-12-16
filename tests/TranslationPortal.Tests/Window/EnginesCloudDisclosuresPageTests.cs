using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// What the cloud engine's detail and Compare all say before a call costs anything or sends anything (G2, G3, G16): the
/// models that serve each step, the per-model free-tier limits (noting voice can run out first and where Google shows
/// limits) and a paid hourly ballpark, and every kind of thing that leaves this PC under the heading that asks it, whole
/// at every admitted size, text size and theme; and the stored key's Replace, Remove and Cancel operated by real pointer
/// and keys, never leaving two answers to one key open together.
/// Through the page's files in headless Edge, the composed app supplying the view with a key stored.
/// </summary>
public sealed class EnginesCloudDisclosuresPageTests
{
    private const string Candidate = "synthetic-key-only-for-tests-DSCL";

    // Each kind of thing an utterance, a call or a sample sends to the provider, as the row says it.
    private static readonly string[] Leaving =
    [
        "microphone’s audio", "other callers’ voices while Incoming or Listening is on", "recognized and translated text",
        "context and voice style", "recent conversation turns", "voice-sample text",
        "check for misuse", "with billing turned on, it does not train on them", "outside the EEA, the UK and Switzerland",
        "people at Google may read them",
    ];

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark, TextSize.Standard, false)]
    [InlineData(1280, 800, ThemeChoice.Light, TextSize.Standard, true)]
    [InlineData(800, 580, ThemeChoice.Light, TextSize.Standard, false)]
    [InlineData(800, 580, ThemeChoice.Dark, TextSize.Standard, true)]
    // At 150 % the window zooms the page: 1280 × 800 and 800 × 580 windows give these CSS viewports.
    [InlineData(853, 533, ThemeChoice.Light, TextSize.Largest, false)]
    [InlineData(533, 387, ThemeChoice.Dark, TextSize.Largest, true)]
    [InlineData(533, 387, ThemeChoice.Light, TextSize.Largest, false)]
    public void The_cloud_detail_and_Compare_all_say_its_models_cost_and_what_leaves_this_PC_whole(
        int width, int height, ThemeChoice theme, TextSize textSize, bool translating)
    {
        var seen = OperateAtCssViewport(width, height, App(theme, textSize, translating), Inspection, page =>
        {
            page.ClickId("nav-engines");
            page.ClickId("gemini-engine-row");
            var painted = page.Evaluate<string>("document.documentElement.dataset.theme + ' ' + getComputedStyle(document.documentElement).colorScheme");
            var faults = page.Evaluate<List<string>>("rowFaults('gemini-engine-card')");
            var gemini = page.Evaluate<Dictionary<string, string>>("shownRows('gemini-engine-card')");
            page.ClickId("local-engine-row");
            faults.AddRange(page.Evaluate<List<string>>("rowFaults('local-engine-card')"));
            var local = page.Evaluate<Dictionary<string, string>>("shownRows('local-engine-card')");

            page.ClickId("compare-engines");
            var heads = page.Evaluate<string[]>("[...document.querySelectorAll('#engine-comparison thead th')].map((cell) => cell.textContent)");
            var compared = page.Evaluate<string[]>("[...document.querySelectorAll('#gemini-engine-compared > *')].map((cell) => visible(cell) ? cell.textContent : '(hidden)')");
            faults.AddRange(page.Evaluate<List<string>>("tableFaults()"));
            // Toggle Compare all closed and open again with real keyboard input on the focused button.
            page.KeyWithText("Enter", 13, "\r");
            var hiddenAfterKey = page.Evaluate<bool>("document.getElementById('engine-comparison').hidden");
            page.KeyWithText("Enter", 13, "\r");
            var reopenedAfterKey = page.Evaluate<bool>("!document.getElementById('engine-comparison').hidden && visible(document.querySelector('#gemini-engine-compared > :nth-child(2)'))");
            var comparedAfterKey = page.Evaluate<string>("document.querySelector('#gemini-engine-compared > :nth-child(2)').textContent");
            return (faults, gemini, local, heads, compared, hiddenAfterKey, reopenedAfterKey, comparedAfterKey, intents: page.Intents(), painted);
        });

        Assert.True(seen.faults.Count == 0, string.Join("\n", seen.faults));
        var shade = theme == ThemeChoice.Dark ? "dark" : "light";
        Assert.Equal(shade + " " + shade, seen.painted);
        Assert.Empty(seen.intents);

        Assert.Equal(["Languages", "Models", "Get ready", "Speed", "Cost", "What leaves this PC"], seen.gemini.Keys);
        foreach (var model in new[] { GeminiCatalogue.RecognitionModel, GeminiCatalogue.TranslationModel, GeminiCatalogue.SynthesisModel })
        {
            Assert.Contains(model, seen.gemini["Models"], StringComparison.Ordinal);
        }

        Assert.Equal(["gemini-transcribe-1", "gemini-3.5-flash-lite", "gemini-3.8-flash-lite-tts"],
            [GeminiCatalogue.RecognitionModel, GeminiCatalogue.TranslationModel, GeminiCatalogue.SynthesisModel]);
        Assert.DoesNotContain("about 300 utterances a day", seen.gemini["Cost"], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\b\d+\s+utterances?\s+a\s+day\b", seen.gemini["Cost"]);
        Assert.Contains("limited per model", seen.gemini["Cost"], StringComparison.Ordinal);
        Assert.Contains("voice can run out first", seen.gemini["Cost"], StringComparison.Ordinal);
        Assert.Contains("Google AI Studio", seen.gemini["Cost"], StringComparison.Ordinal);
        Assert.Contains("roughly $0.40 an hour of two-way talk", seen.gemini["Cost"], StringComparison.Ordinal);
        Assert.All(Leaving, part => Assert.Contains(part, seen.gemini["What leaves this PC"], StringComparison.Ordinal));
        Assert.Equal(18, seen.gemini["Languages"].Split(", ").Length);

        // The engine that runs here names no models and sends nothing, voice style included (G2).
        Assert.Equal(["Languages", "Get ready", "Speed", "Cost", "What leaves this PC"], seen.local.Keys);
        Assert.Contains("voice style stay on this PC", seen.local["What leaves this PC"], StringComparison.Ordinal);

        Assert.Equal(["Engine", "Cost", "What leaves this PC", "Speed", "Languages", "Readiness"], seen.heads);
        Assert.Equal(seen.gemini["Cost"], seen.compared[1]);
        Assert.True(seen.hiddenAfterKey);
        Assert.True(seen.reopenedAfterKey);
        Assert.Equal(seen.gemini["Cost"], seen.comparedAfterKey);
        Assert.Equal(seen.gemini["What leaves this PC"], seen.compared[2]);
        Assert.Equal(seen.gemini["Languages"], seen.compared[4]);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark, TextSize.Standard)]
    [InlineData(533, 387, ThemeChoice.Light, TextSize.Largest)]
    public void Replace_pressed_while_the_removal_question_stands_ends_it_and_Cancel_returns_to_the_stored_key(
        int width, int height, ThemeChoice theme, TextSize textSize)
    {
        var seen = OperateAtCssViewport(width, height, App(theme, textSize, translating: false), Inspection, page =>
        {
            var states = new List<string>();
            page.ClickId("nav-engines");
            page.ClickId("gemini-engine-row");

            // By the pointer: Remove asks, Replace ends the question and opens the form, Cancel closes it.
            page.ClickId("remove-gemini-key");
            states.Add(page.Evaluate<string>("keyPanel()"));
            page.ClickId("replace-gemini-key");
            states.Add(page.Evaluate<string>("keyPanel()"));
            page.ClickId("cancel-gemini-key-replacement");
            states.Add(page.Evaluate<string>("keyPanel()"));

            // By the keys: from Replace, where Cancel left the focus, Tab to Remove and Enter; from the Keep key the
            // question focuses, Tab to Replace and Enter; then Tab to Cancel and Enter.
            states.Add(TabTo(page, "remove-gemini-key"));
            page.KeyWithText("Enter", 13, "\r");
            states.Add(page.Evaluate<string>("keyPanel()"));
            states.Add(TabTo(page, "replace-gemini-key"));
            page.KeyWithText("Enter", 13, "\r");
            states.Add(page.Evaluate<string>("keyPanel()"));
            states.Add(TabTo(page, "cancel-gemini-key-replacement"));
            page.KeyWithText("Enter", 13, "\r");
            states.Add(page.Evaluate<string>("keyPanel()"));
            return (states, intents: page.Intents());
        });

        const string Asking = "stored question form:hidden remove:hidden replace cancel:hidden focus:keep-gemini-key";
        const string Replacing = "stored question:hidden form remove replace:hidden cancel focus:gemini-key";
        const string Stored = "stored question:hidden form:hidden remove replace cancel:hidden focus:replace-gemini-key";
        Assert.Equal(
            [Asking, Replacing, Stored, "remove-gemini-key", Asking, "replace-gemini-key", Replacing, "cancel-gemini-key-replacement", Stored],
            seen.states);
        Assert.Empty(seen.intents);
    }

    // Presses Tab until the focus reaches the control with `id`, a few presses at most, and says where it stopped.
    private static string TabTo(PointerSession page, string id)
    {
        for (var press = 0; press < 8 && page.Evaluate<string>("document.activeElement.id") != id; press++)
        {
            page.Key("Tab", 9);
        }

        return page.Evaluate<string>("document.activeElement.id");
    }

    private static PageStep[] App(ThemeChoice theme, TextSize textSize, bool translating)
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.ChooseTextSize(textSize).IsSaved);
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating", 901)["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    /// <summary>
    /// <c>shownRows(card)</c>: each row the card shows, label to words (or "(hidden)"), in order. <c>rowFaults(card)</c>:
    /// a shown row's words cut or running past the card, the card or the page overflowing sideways. <c>tableFaults()</c>:
    /// a Compare all cell not shown or whose words are cut, or the page scrolling sideways. <c>keyPanel()</c>: which of
    /// the stored key with its last four characters, the key's question, form, Remove, Replace and Cancel show, and where
    /// the focus is.
    /// </summary>
    private const string Inspection = """
        function visible(element) {
          const box = element.getBoundingClientRect();
          const style = getComputedStyle(element);
          return box.width > 0 && box.height > 0 && style.visibility === 'visible' && Number(style.opacity) > 0;
        }
        function shownRows(id) {
          const rows = {};
          for (const row of document.querySelectorAll('#' + id + ' .engine-compare > div')) {
            const [label, words] = [row.querySelector('dt'), row.querySelector('dd')];
            if (visible(label)) rows[label.textContent] = visible(words) ? words.textContent : '(hidden)';
          }
          return rows;
        }
        function cut(element) {
          return element.scrollWidth > element.clientWidth + 1 || element.scrollHeight > element.clientHeight + 1;
        }
        function rowFaults(id) {
          const faults = [];
          const card = document.getElementById(id);
          const edge = card.getBoundingClientRect();
          for (const part of card.querySelectorAll('.engine-compare dt, .engine-compare dd')) {
            if (!part.getClientRects().length) continue;
            const box = part.getBoundingClientRect();
            if (cut(part)) faults.push(id + ': "' + part.textContent.slice(0, 40) + '" is cut');
            if (box.left < edge.left - 0.5 || box.right > edge.right + 0.5) faults.push(id + ': "' + part.textContent.slice(0, 40) + '" runs past the card');
          }
          if (card.scrollWidth > card.clientWidth + 1) faults.push(id + ' overflows sideways');
          const main = document.querySelector('main');
          if (main.scrollWidth > main.clientWidth + 1) faults.push('the page overflows sideways at ' + innerWidth + 'x' + innerHeight);
          return faults;
        }
        function tableFaults() {
          const faults = [];
          for (const cell of document.querySelectorAll('#engine-comparison th, #engine-comparison td')) {
            if (!visible(cell)) faults.push('"' + cell.textContent.slice(0, 40) + '" is not shown in Compare all');
            else if (cut(cell)) faults.push('"' + cell.textContent.slice(0, 40) + '" is cut in Compare all');
          }
          const pane = document.querySelector('#engines-view > .page');
          if (pane.scrollWidth > pane.clientWidth + 1) faults.push('the Engines view scrolls sideways with Compare all shown');
          return faults;
        }
        function keyPanel() {
          const shown = (id) => { const element = document.getElementById(id); return !element.hidden && element.getClientRects().length > 0; };
          const parts = [['stored', 'gemini-stored-key-box'], ['question', 'gemini-remove-confirm'], ['form', 'gemini-key-form'], ['remove', 'remove-gemini-key'],
            ['replace', 'replace-gemini-key'], ['cancel', 'cancel-gemini-key-replacement']];
          const words = parts.map(([name, id]) => name + (shown(id) ? '' : ':hidden'));
          if (document.getElementById('gemini-key-mask').textContent !== 'DSCL') words[0] += ':no-last-four';
          return words.join(' ') + ' focus:' + document.activeElement.id;
        }
        """;
}
