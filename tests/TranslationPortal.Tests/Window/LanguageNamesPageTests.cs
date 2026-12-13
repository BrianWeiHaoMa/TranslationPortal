using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Languages named in words wherever they show (G4, G16, G18): with Korean and Brazilian Portuguese profiles governing
/// under an engine that offers neither, no visible text or accessible name holds a stored name as a word, and the
/// longest name shows whole, or cut with an ellipsis and whole in its title; Engines' cards list what each engine
/// offers, as the host says it, before a download or a key, with every control still reached; transcript text takes a
/// face with its glyphs and its own direction. Through the page's files in headless Edge, the composed app supplying the view.
/// </summary>
public sealed partial class LanguageNamesPageTests
{
    // Every rendered text and accessible name in sight: the body's text, and the labels and titles of shown elements.
    private const string Said = """
        (() => [document.body.innerText, ...Array.from(document.querySelectorAll('[aria-label], [title], [placeholder]'))
          .filter(each => each.checkVisibility())
          .flatMap(each => [each.getAttribute('aria-label'), each.title, each.getAttribute('placeholder')]).filter(Boolean)].join('\n'))()
        """;

    // Each shown text holding the longest name, judged on its nearest block: [checked, faults...]. A block is whole, or,
    // where `cutAllowed`, cut with an ellipsis and its whole text in its title; neither spills past its parent.
    internal const string Fit = """
        (cutAllowed => {
          const faults = [];
          let checked = 0;
          for (const element of Array.from(document.querySelectorAll('body *')).filter(each => each.checkVisibility())) {
            const own = element.tagName === 'SELECT' ? (element.selectedOptions[0]?.textContent ?? '')
              : ['OPTION', 'OPTGROUP', 'SCRIPT', 'STYLE'].includes(element.tagName) ? ''
              : Array.from(element.childNodes).filter(node => node.nodeType === 3).map(node => node.textContent).join('');
            if (!own.includes('Brazilian Portuguese')) continue;
            let block = element;
            while (getComputedStyle(block).display.startsWith('inline') && block.tagName !== 'SELECT' && block.parentElement) block = block.parentElement;
            checked++;
            const whole = block.scrollWidth <= block.clientWidth + 1;
            const cut = getComputedStyle(block).textOverflow === 'ellipsis' && (block.title || '').includes('Brazilian Portuguese');
            const box = block.getBoundingClientRect();
            const parent = block.parentElement.getBoundingClientRect();
            if (!(whole || (cutAllowed && cut))) faults.push((block.id || block.className) + ' cut: ' + block.textContent.trim());
            if (box.right > parent.right + 1 && getComputedStyle(block.parentElement).overflowX === 'visible') faults.push((block.id || block.className) + ' spills');
          }
          return [String(checked), ...faults];
        })
        """;

    private static AppRig KoreanAndBrazilianPortugueseUnderTheLocalEngine(TextSize size = TextSize.Standard)
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        var outgoing = app.Settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "");
        Assert.True(app.Settings.SelectProfile(outgoing.ProfileId!).IsSaved);
        var incoming = app.Settings.CreateProfile("São Paulo friends", Language.BrazilianPortuguese, Language.English, "");
        Assert.True(app.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();
        return app;
    }

    private static PageStep[] WithEntries(AppRig app) => [.. app.Sent.Select(Deliver),
        Deliver(WindowMessages.Entry(new TranscriptEntry(1, 4, Direction.Outgoing, "오른쪽에 적이 둘 있어", "Two enemies on the right",
            UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(1500), RecognizedLanguage: Language.Korean, TranslatedLanguage: Language.English))),
        Deliver(WindowMessages.Entry(new TranscriptEntry(2, 4, Direction.Incoming, "Nice, let's push now", "Boa, vamos avançar agora",
            UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(2100), RecognizedLanguage: Language.English, TranslatedLanguage: Language.BrazilianPortuguese)))];

    [GeneratedRegex(@"\b(ko|pt)\b")]
    private static partial Regex StoredName();

    [Fact]
    public void No_view_menu_or_accessible_name_says_a_stored_name()
    {
        using var app = KoreanAndBrazilianPortugueseUnderTheLocalEngine();

        var said = OperateAtCssViewport(1280, 800, WithEntries(app), "", page =>
        {
            var texts = new List<(string Where, string Text)> { ("Session", page.Evaluate<string>(Said)) };
            void After(string where, Action act)
            {
                act();
                texts.Add((where, page.Evaluate<string>(Said)));
                page.Key("Escape", 0x1B);
            }

            After("Copy menu", () => page.ClickId("entry-2-copy"));
            After("Transcript's Copy menu", () => page.ClickId("copy-transcript"));
            After("Profile menu", () => page.ClickId("profile-chip"));
            After("Profiles", () => page.ClickId("nav-profiles"));
            After("Voices", () => { page.ClickId("nav-voices"); });
            return texts;
        });

        Assert.Contains(said, each => each.Where == "Profiles" && each.Text.Contains("Brazilian Portuguese", StringComparison.Ordinal));
        Assert.Contains(said, each => each.Where == "Copy menu" && each.Text.Contains("Brazilian Portuguese", StringComparison.Ordinal));
        Assert.Contains(said, each => each.Where == "Voices" && each.Text.Contains("Brazilian Portuguese · not offered by Local engine", StringComparison.Ordinal));
        Assert.All(said, each => Assert.False(StoredName().IsMatch(each.Text), each.Where + " says " + StoredName().Match(each.Text).Value));
    }

    [Theory]
    [InlineData(1280, 800, TextSize.Standard)]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void The_longest_name_shows_whole_or_cut_with_its_whole_text_in_its_title(int width, int height, TextSize size)
    {
        using var app = KoreanAndBrazilianPortugueseUnderTheLocalEngine(size);
        var cutAllowed = width < 1280 ? "true" : "false";

        var found = OperateAtCssViewport(width, height, WithEntries(app), "", page =>
        {
            var results = new List<string[]>();
            void Measure(string where)
            {
                var fit = page.Evaluate<string[]>(Fit + "(" + cutAllowed + ")");
                results.Add([where + ":" + fit[0], .. fit[1..].Select(fault => where + ": " + fault)]);
            }

            page.ClickId("nav-profiles");
            Measure("Profiles");
            page.ClickId("profile-chip");
            Measure("Profile menu");
            page.ClickId("profile-menu-edit-incoming");
            Measure("Editor");
            return results;
        });

        Assert.All(found, each => Assert.NotEqual("0", each[0].Split(':')[1]));
        Assert.Empty(found.SelectMany(each => each[1..]));
    }

    [Fact]
    public void Each_engine_card_lists_the_languages_the_host_gives_it_with_nothing_downloaded_and_no_key()
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.PageLoaded();
        var local = WindowMessages.LocalModels(new LocalModelsState(false, false, 4 * 1024 * 1024, null, null), removing: false);

        var shown = Run([.. app.Sent.Select(Deliver), Deliver(local), Click("nav-engines")]);
        Assert.Equal("English, Japanese, Mandarin Chinese", shown.TextOf("local-engine-languages"));
        Assert.Equal(
            "English, Japanese, Mandarin Chinese, Korean, Spanish, Brazilian Portuguese, French, German, Russian, Italian, "
            + "Polish, Turkish, Vietnamese, Indonesian, Dutch, Hindi, Cantonese, Filipino",
            shown.TextOf("gemini-engine-languages"));

        // With Gemini selected, its list as the stand-in now offers it.
        app.Gemini.SetLanguages(Language.English, Language.Japanese, Language.MandarinChinese, Language.Korean);
        app.Gemini.SetReady(true);
        Assert.True((bool)app.PageAsks(950, "choose-engine", new JsonObject { ["engine"] = "gemini" })["accepted"]!);
        var changed = Run([.. app.Sent.Select(Deliver), Deliver(local), Click("nav-engines")]);
        Assert.Equal("English, Japanese, Mandarin Chinese, Korean", changed.TextOf("gemini-engine-languages"));
        Assert.Equal("English, Japanese, Mandarin Chinese", changed.TextOf("local-engine-languages"));
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void The_cards_lists_overlap_nothing_and_each_cards_controls_are_reached_by_the_views_scroll(int width, int height, TextSize size)
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        app.PageLoaded();
        var local = WindowMessages.LocalModels(new LocalModelsState(false, false, 4 * 1024 * 1024, null, null), removing: false);

        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(local), Click("nav-engines")], "", page =>
        {
            // Each row's term and words inside the list, above the next row; each list above what follows it.
            var found = page.Evaluate<List<string>>("""
                (() => Array.from(document.querySelectorAll('.engine-compare')).flatMap(list => {
                  const edges = list.getBoundingClientRect();
                  const rows = Array.from(list.children).map(row => Array.from(row.children).map(part => part.getBoundingClientRect()));
                  const faults = rows.flatMap((parts, index) => {
                    const bottom = Math.max(...parts.map(part => part.bottom));
                    const next = rows[index + 1];
                    return [parts.some(part => part.right > edges.right + 1 || part.left < edges.left - 1) ? list.getAttribute('aria-label') + ' row ' + index + ' spills' : null,
                      next && Math.min(...next.map(part => part.top)) < bottom - 1 ? list.getAttribute('aria-label') + ' row ' + index + ' overlaps the next' : null];
                  });
                  const after = list.nextElementSibling?.getBoundingClientRect();
                  return [...faults, after && after.top < edges.bottom - 1 ? list.getAttribute('aria-label') + ' overlaps what follows' : null].filter(Boolean);
                }))()
                """);
            foreach (var id in new[] { "download-local-models", "gemini-key", "save-gemini-key" })
            {
                // Each engine's controls are in its own detail, opened from the list.
                page.ClickId(id.Contains("gemini", StringComparison.Ordinal) ? "gemini-engine-row" : "local-engine-row");
                var hit = page.Evaluate<bool>("(() => { const element = document.getElementById('" + id + "'); element.scrollIntoView({ block: 'nearest' });"
                    + " const box = element.getBoundingClientRect(); const at = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);"
                    + " return element.checkVisibility() && (at === element || element.contains(at)); })()");
                if (!hit)
                {
                    found.Add(id + " is not reached");
                }
            }

            return found;
        });

        Assert.Empty(faults);
    }

    [Fact]
    public void Korean_text_takes_a_Korean_face_first_and_every_line_its_own_direction()
    {
        static TranscriptEntry In(int number, Language language, string text) => new(number, 4, Direction.Outgoing, text, "Two enemies on the right",
            UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(1500), RecognizedLanguage: language, TranslatedLanguage: Language.English);

        using var app = new AppRig();
        app.PageLoaded();
        var page = Run([.. app.Sent.Select(Deliver),
            Deliver(WindowMessages.Entry(In(1, Language.Korean, "오른쪽에 적이 둘 있어"))),
            Deliver(WindowMessages.Entry(In(2, Language.Japanese, "右に敵が二人いる"))),
            Deliver(WindowMessages.Entry(In(3, Language.MandarinChinese, "右边有两个敌人"))),
            ReadStyle("#entry-1-recognized", "font-family"), ReadStyle("#entry-2-recognized", "font-family"),
            ReadStyle("#entry-3-recognized", "font-family"), ReadStyle("#entry-1-recognized", "direction")]);

        var korean = page.Styles["#entry-1-recognized font-family"];
        Assert.True(korean.IndexOf("Malgun Gothic", StringComparison.Ordinal) is >= 0 and var at
            && at < korean.IndexOf("Yu Gothic UI", StringComparison.Ordinal) && at < korean.IndexOf("Microsoft YaHei UI", StringComparison.Ordinal), korean);
        Assert.Equal("\"Segoe UI Variable Text\", \"Segoe UI\", \"Yu Gothic UI\", \"Meiryo UI\", \"Microsoft YaHei UI\", sans-serif", page.Styles["#entry-2-recognized font-family"]);
        Assert.Equal("\"Segoe UI Variable Text\", \"Segoe UI\", \"Microsoft YaHei UI\", \"Yu Gothic UI\", sans-serif", page.Styles["#entry-3-recognized font-family"]);
        foreach (var number in new[] { 1, 2, 3 })
        {
            Assert.Matches($"<p[^>]*id=\"entry-{number}-recognized\"[^>]*dir=\"auto\"|<p[^>]*dir=\"auto\"[^>]*id=\"entry-{number}-recognized\"", page.Dom);
            Assert.Matches($"<p[^>]*id=\"entry-{number}-translated\"[^>]*dir=\"auto\"|<p[^>]*dir=\"auto\"[^>]*id=\"entry-{number}-translated\"", page.Dom);
        }
    }

    [Fact]
    public void The_sample_hints_quoted_sentence_takes_its_own_direction_and_language()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent(new(16_000, 1)).Sound = _ => 0.25f;
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test"}""");
        app.WaitForView(view => (bool)view["headphoneTest"]!["active"]!);
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人");
        app.Steps.EndTranslate("Two enemies on the right.");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));

        var page = Run([.. app.Sent.Select(Deliver), Click("nav-voices")]);

        Assert.Matches("<bdi[^>]*dir=\"auto\"[^>]*>Two enemies on the right.</bdi>", page.TextOf("voices-en-sample-hint"));
        Assert.Matches("<bdi[^>]*lang=\"en\"", page.TextOf("voices-en-sample-hint"));
    }
}
