using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The filters of a long voice card in the Voices view, operated with a real pointer and keys through the composed app:
/// Accent chips only where the voices carry more than one accent (Local English), Voice chips and a search over names and
/// Google's descriptions of Gemini's voices, none on a short card; filtering hides rows in place, so choosing and sampling
/// a filtered row keeps focus and the filter, a sample message for a hidden voice stands at its card's head with a retry
/// that shows its row, and a filter matching nothing offers Show all (G7, G29, P3, P4), fitting every window size in both
/// themes.
/// </summary>
public sealed class VoiceFiltersPageTests
{
    private static readonly string[] BritishMale = ["bm_daniel", "bm_fable", "bm_george", "bm_lewis"];

    public static TheoryData<int, int, bool, ThemeChoice> Sizes() => new()
    {
        { 1280, 800, false, ThemeChoice.Light },
        { 1280, 800, true, ThemeChoice.Dark },
        { 800, 580, false, ThemeChoice.Dark },
        { 533, 387, false, ThemeChoice.Light },
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Local_English_filters_by_accent_and_voice_Mandarin_by_voice_and_short_cards_have_no_filters(
        int width, int height, bool docked, ThemeChoice theme)
    {
        using var app = LocalApp(theme);
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, OpenVoices(app, docked), "", page =>
        {
            page.ClickId("voice-language-en");
            Assert.Equal(["voices-en-accent-all", "voices-en-accent-american", "voices-en-accent-british", "voices-en-gender-all",
                "voices-en-gender-female", "voices-en-gender-male", "voices-en-filter"], FilterControls(page, "en"));
            Assert.Equal("28 voices", Count(page, "en"));
            Assert.Equal("polite", page.Evaluate<string>("document.querySelector('#voices-en .voice-count').getAttribute('aria-live')"));
            AssertFits(page, "en");

            page.ClickId("voices-en-accent-british");
            page.ClickId("voices-en-gender-male");
            Assert.Equal("4 of 28 voices", Count(page, "en"));
            Assert.Equal(BritishMale, ShownVoices(page, "en"));
            Assert.Equal(["false", "false", "true"], Pressed(page, "accent"));
            AssertFits(page, "en");

            // A filtered row is chosen by pointer: In use takes Use's place, focus moves to its Sample, the filter holds.
            var relayed = 0;
            page.ClickId("use-voice-en-bm_george");
            Assert.Equal("bm_george", (string?)LastIntent(page, VoiceMessages.ChooseVoiceName)["voice"]);
            relayed = page.Relay(app, relayed);
            Assert.Equal("bm_george", app.Settings.Current.VoiceFor(EngineName.Local, Language.English));
            Assert.Equal("sample-voice-en-bm_george", FocusedId(page));
            Assert.Equal(BritishMale, ShownVoices(page, "en"));

            // And by keys: Tab reaches the next shown row's Use, Enter chooses it.
            page.Key("Tab", 9);
            Assert.Equal("use-voice-en-bm_lewis", FocusedId(page));
            page.KeyWithText("Enter", 13, "\r");
            Assert.Equal("bm_lewis", (string?)LastIntent(page, VoiceMessages.ChooseVoiceName)["voice"]);
            relayed = page.Relay(app, relayed);
            Assert.Equal("sample-voice-en-bm_lewis", FocusedId(page));
            page.ClickId("sample-voice-en-bm_daniel");
            Assert.Equal("bm_daniel", (string?)LastIntent(page, "sample-voice")["voice"]);
            page.Relay(app, relayed);
            Assert.Equal("preparing", page.Evaluate<string>("document.getElementById('sample-voice-en-bm_daniel').dataset.state"));
            Assert.Equal("4 of 28 voices", Count(page, "en"));

            page.ClickId("voice-language-ja");
            Assert.Empty(FilterControls(page, "ja"));
            page.ClickId("voice-language-es");
            Assert.Empty(FilterControls(page, "es"));
            page.ClickId("voice-language-zh");
            Assert.Equal(["voices-zh-gender-all", "voices-zh-gender-female", "voices-zh-gender-male", "voices-zh-filter"], FilterControls(page, "zh"));
            page.ClickId("voices-zh-gender-female");
            Assert.Equal("4 of 8 voices", Count(page, "zh"));
            Assert.All(ShownVoices(page, "zh"), voice => Assert.StartsWith("zf_", voice, StringComparison.Ordinal));
            AssertFits(page, "zh");

            // Back on English, its filter and the rows it shows are as they were.
            page.ClickId("voice-language-en");
            Assert.Equal(BritishMale, ShownVoices(page, "en"));
            Assert.Equal("4 of 28 voices", Count(page, "en"));
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Gemini_cards_filter_by_voice_and_by_name_or_style_and_Show_all_recovers_from_no_match(int width, int height, ThemeChoice theme)
    {
        var gemini = new ScriptedEngine(EngineName.Gemini)
        {
            NamedVoices = new Dictionary<Language, IReadOnlyList<string>>
            {
                [Language.English] = GeminiCatalogue.Voices,
                [Language.Japanese] = GeminiCatalogue.Voices,
                [Language.MandarinChinese] = GeminiCatalogue.Voices,
            },
        };
        gemini.SetReady(true);
        using var app = new AppRig(gemini: gemini);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        VoicesPage.WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");

        OperateAtCssViewport(width, height, OpenVoices(app, docked: false), "", page =>
        {
            page.ClickId("voice-language-en");
            Assert.Equal(["voices-en-gender-all", "voices-en-gender-female", "voices-en-gender-male", "voices-en-filter"], FilterControls(page, "en"));
            Assert.Equal("Filter by name or style…", page.Evaluate<string>("document.getElementById('voices-en-filter').placeholder"));
            Assert.Equal("Warm · female", page.Evaluate<string>(
                "document.getElementById('sample-voice-en-Sulafat').closest('.voice-row').querySelector('.voice-detail').textContent"));
            AssertFits(page, "en");
            var asked = page.Intents().Length;

            page.ClickId("voices-en-filter");
            page.TypeText("warm");
            Assert.Equal(["Sulafat"], ShownVoices(page, "en"));
            Assert.Equal("1 of 30 voices", Count(page, "en"));

            // Nothing matches: the card says so and Show all, reached by Tab and pressed by Enter, restores every row.
            page.TypeText("zz");
            Assert.Empty(ShownVoices(page, "en"));
            Assert.Equal("No voices match that filter.", page.Evaluate<string>("document.querySelector('#voices-en .voice-filter-empty span').textContent"));
            AssertFits(page, "en");
            page.Key("Tab", 9);
            Assert.Equal("voices-en-show-all", FocusedId(page));
            page.KeyWithText("Enter", 13, "\r");
            Assert.Equal(30, ShownVoices(page, "en").Count);
            Assert.Equal("30 voices", Count(page, "en"));
            Assert.Equal("voices-en-filter", FocusedId(page));
            Assert.Equal("", page.Evaluate<string>("document.getElementById('voices-en-filter').value"));

            page.TypeText("FIRM");
            Assert.Equal(["Kore", "Orus", "Alnilam"], ShownVoices(page, "en"));
            page.ClickId("voices-en-gender-female");
            Assert.Equal(["Kore"], ShownVoices(page, "en"));
            Assert.Equal("1 of 30 voices", Count(page, "en"));
            page.ClickId("voices-en-gender-male");
            Assert.Equal(["Orus", "Alnilam"], ShownVoices(page, "en"));

            page.ClickId("voices-en-filter");
            page.TypeText("x");
            Assert.Empty(ShownVoices(page, "en"));
            page.ClickId("voices-en-show-all");
            Assert.Equal(30, ShownVoices(page, "en").Count);
            Assert.Equal(["true", "false", "false"], Pressed(page, "gender"));
            Assert.Equal("voices-en-filter", FocusedId(page));
            // Filtering asks the host for nothing: no sample, no choice.
            Assert.Equal(asked, page.Intents().Length);

            page.ClickId("voice-language-zh");
            Assert.Equal(["voices-zh-gender-all", "voices-zh-gender-female", "voices-zh-gender-male", "voices-zh-filter"], FilterControls(page, "zh"));
            Assert.Equal("Upbeat · male", page.Evaluate<string>(
                "document.getElementById('sample-voice-zh-Puck').closest('.voice-row').querySelector('.voice-detail').textContent"));
            AssertFits(page, "zh");
            return true;
        });
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void A_sample_message_for_a_voice_the_filter_hides_stands_at_the_card_head_and_its_retry_shows_and_samples_that_voice(
        int width, int height, ThemeChoice theme)
    {
        using var app = LocalApp(theme);
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, OpenVoices(app, docked: false), "", page =>
        {
            page.ClickId("voice-language-en");
            page.ClickId("sample-voice-en-bf_emma");
            var relayed = page.Relay(app, 0);
            Assert.Equal("voice-row", MessagePlace(page));

            // The message leaves the hidden row for the space under the filters: the chip pressed stays where it was.
            var chipTop = Top(page, "voices-en-gender-male");
            page.ClickId("voices-en-gender-male");
            Assert.Equal(chipTop, Top(page, "voices-en-gender-male"), 0.5);
            Assert.DoesNotContain("bf_emma", ShownVoices(page, "en"));
            Assert.Equal("above the list", MessagePlace(page));
            Assert.True(page.Evaluate<bool>("""
                (() => {
                  const panel = document.getElementById('voice-sample-setback');
                  panel.scrollIntoView({ block: 'nearest' });
                  const box = panel.getBoundingClientRect();
                  const hit = document.elementFromPoint(box.left + box.width / 2, box.top + Math.min(box.height / 2, 12));
                  return box.height > 0 && panel.contains(hit) && !document.querySelector('.voice-sample-message-slot');
                })()
                """));

            // The engine becomes ready: the message offers the retry, which shows every voice again and samples that one.
            var sent = app.Sent.Count;
            app.Local.SetReady(true);
            app.Settle();
            foreach (var message in app.Sent.Skip(sent).ToArray())
            {
                page.Deliver(message);
            }

            Assert.Equal("above the list", MessagePlace(page));
            ClickSelector(page, "#voice-sample-setback .message-retry");
            Assert.Contains("bf_emma", ShownVoices(page, "en"));
            Assert.Equal("28 voices", Count(page, "en"));
            Assert.Equal("bf_emma", (string?)LastIntent(page, "sample-voice")["voice"]);
            Assert.Equal("sample-voice-en-bf_emma", FocusedId(page));
            Assert.True(page.Evaluate<bool>("""
                (() => {
                  const control = document.activeElement.getBoundingClientRect();
                  const pane = document.activeElement.closest('.page').getBoundingClientRect();
                  return control.top >= pane.top - 1 && control.bottom <= pane.bottom + 1;
                })()
                """), "The focused Sample is out of the pane's sight.");
            page.Relay(app, relayed);
            Assert.True(page.Evaluate<bool>("document.getElementById('voice-sample-setback').hidden"));
            Assert.Equal("preparing", page.Evaluate<string>("document.getElementById('sample-voice-en-bf_emma').dataset.state"));
            Assert.Equal("sample-voice-en-bf_emma", FocusedId(page));
            return true;
        });
    }

    private static AppRig LocalApp(ThemeChoice theme)
    {
        Language[] offered = [Language.English, Language.Japanese, Language.MandarinChinese, Language.Spanish];
        var local = new ScriptedEngine(EngineName.Local)
        {
            NamedVoices = offered.ToDictionary(language => language, language => LocalVoices.Of(language)),
        };
        local.SetLanguages(offered);
        var app = new AppRig(local: local);
        try
        {
            Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
            app.MakeEverythingPresent();
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    // The app's messages so far delivered to the page, with the transcript docked beside the panes when asked, then Voices.
    private static PageStep[] OpenVoices(AppRig app, bool docked)
    {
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

        steps.Add(Click("nav-voices"));
        return [.. steps];
    }

    private static List<string> FilterControls(PointerSession page, string language) => page.Evaluate<List<string>>(
        $"[...document.querySelectorAll('#voices-{language} .voice-filters :is(button, input)')].map((control) => control.id)");

    private static List<string> ShownVoices(PointerSession page, string language) => page.Evaluate<List<string>>(
        $"[...document.querySelectorAll('#voices-{language} .voice-row')].filter((row) => !row.hidden && row.getClientRects().length)"
        + ".map((row) => decodeURIComponent(row.querySelector('.voice-sample').id.replace('sample-voice-" + language + "-', '')))");

    private static string Count(PointerSession page, string language) =>
        page.Evaluate<string>($"document.querySelector('#voices-{language} .voice-count').textContent");

    private static List<string> Pressed(PointerSession page, string kind) => page.Evaluate<List<string>>(
        $"[...document.querySelectorAll('.voice-language:not([hidden]) .seg[id*=\"-{kind}-\"]')].map((chip) => chip.getAttribute('aria-pressed'))");

    private static string FocusedId(PointerSession page) => page.Evaluate<string>("document.activeElement?.id ?? ''");

    // Where the sample's setback stands: beside its voice's row, or in the card shown just above its list.
    private static string MessagePlace(PointerSession page) => page.Evaluate<string>("""
        (() => {
          const panel = document.getElementById('voice-sample-setback');
          if (panel.hidden) return 'hidden';
          if (panel.parentElement.classList.contains('voice-sample-message-slot')) return 'voice-row';
          return panel.parentElement.matches('.voice-language:not([hidden])') && panel.nextElementSibling?.classList.contains('voice-list')
            ? 'above the list' : 'elsewhere: ' + panel.parentElement.className;
        })()
        """);

    // The element's top in the viewport once it is scrolled into sight, as a click would first scroll it.
    private static double Top(PointerSession page, string id) => page.Evaluate<double>(
        "(() => { const element = document.getElementById(" + JsonSerializer.Serialize(id) + "); element.scrollIntoView({ block: 'nearest' });"
        + " return element.getBoundingClientRect().top; })()");

    private static JsonNode LastIntent(PointerSession page, string name) =>
        page.Intents().Select(text => JsonNode.Parse(text)!).Last(intent => (string?)intent["name"] == name)["arguments"]!;

    private static void ClickSelector(PointerSession page, string selector)
    {
        var middle = page.Evaluate<double[]>(
            "(() => { const element = document.querySelector(" + JsonSerializer.Serialize(selector) + "); element.scrollIntoView({ block: 'nearest' });"
            + " const box = element.getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
        page.Move(middle[0], middle[1]);
        page.Press(middle[0], middle[1]);
        page.Release(middle[0], middle[1]);
    }

    // Nothing in the shown card's filters leaves the card or is cut or covered, and the page scrolls no way sideways.
    private static void AssertFits(PointerSession page, string language)
    {
        var issues = page.Evaluate<List<string>>($$"""
            (() => {
              const issues = [];
              const tolerance = 1;
              const main = document.querySelector('main');
              if (main.scrollWidth > main.clientWidth + tolerance) issues.push('main scrolls sideways');
              const card = document.getElementById('voices-{{language}}');
              if (card.hidden) return ['the card is hidden'];
              if (card.scrollWidth > card.clientWidth + tolerance) issues.push('the card overflows');
              const pane = card.closest('.page');
              if (pane.scrollWidth > pane.clientWidth + tolerance) issues.push('the pane scrolls sideways');
              const edges = card.getBoundingClientRect();
              const parts = [...card.querySelectorAll('.voice-filters :is(button, input, .voice-filter-label), .voice-filter-empty:not([hidden]) :is(span, button), .voice-count')];
              for (const part of parts) {
                const box = part.getBoundingClientRect();
                const name = part.id || part.className || part.textContent;
                if (box.left < edges.left - tolerance || box.right > edges.right + tolerance) issues.push(name + ' leaves the card');
                if (part.tagName !== 'INPUT' && part.scrollWidth > part.clientWidth + tolerance) issues.push(name + ' is cut');
                part.scrollIntoView({ block: 'nearest' });
                const shown = part.getBoundingClientRect();
                const hit = document.elementFromPoint(shown.left + shown.width / 2, shown.top + shown.height / 2);
                if (!part.contains(hit)) issues.push(name + ' is covered by ' + (hit?.id || hit?.className));
              }
              const bar = card.querySelector('.voice-filters');
              if (bar && bar.scrollWidth > bar.clientWidth + tolerance) issues.push('the filters overflow');
              return issues;
            })()
            """);
        Assert.Empty(issues);
    }
}
