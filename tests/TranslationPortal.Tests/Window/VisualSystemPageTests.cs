using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class VisualSystemPageTests
{
    private static readonly string[] Views = ["session", "profiles", "audio-devices", "engines", "outgoing", "incoming", "hotkeys", "voices", "general"];
    private static readonly (int Width, int Height)[] Viewports = [(800, 580), (1280, 800)];

    [Fact]
    public void Rendered_text_and_icons_share_their_scales_across_views_and_densities()
    {
        using var app = new AppRig();
        app.PageLoaded();
        List<PageStep> steps = [.. app.Sent.Select(Deliver), Inspect("first-run Session")];
        var at = app.Sent.Count;
        app.MakeEverythingPresent();
        app.Settle();
        steps.AddRange(app.Sent.Skip(at).Select(Deliver));
        steps.Add(Inspect("ready Session"));
        steps.Add(Deliver(WindowMessages.Entry(new(1, 1, Direction.Outgoing, "One", "Uno", UtteranceOutcome.Voiced, null))));
        steps.AddRange(VisitViews());
        steps.Add(Click("profile-chip"));
        steps.Add(Inspect("profile menu"));

        foreach (var (width, height) in Viewports)
        {
            RunAtCssViewport(width, height, [.. steps], ReadScales);
        }
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void All_eight_non_session_views_share_page_and_card_padding(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        // Profiles' one card, the separate-Incoming switch, shows from two profiles.
        Assert.True(app.Settings.CreateProfile("Second profile", Language.MandarinChinese, Language.English, "").IsSaved);
        app.PageLoaded();
        app.Settle();
        RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver),
            .. Views.Where(view => view != "session").SelectMany(view => new[] { Click("nav-" + view), Inspect(view) }),
            Inspect("verify"),
        ], ReadSpacing);
    }

    [Theory]
    [InlineData(ThemeChoice.Light, 800, 580)]
    [InlineData(ThemeChoice.Dark, 800, 580)]
    [InlineData(ThemeChoice.Light, 1280, 800)]
    [InlineData(ThemeChoice.Dark, 1280, 800)]
    public void On_and_off_switches_use_the_shared_component_and_have_contrast_on_their_surfaces(
        ThemeChoice theme, int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var second = app.Settings.CreateProfile("Second profile", Language.Japanese, Language.English, "");
        Assert.True(second.IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.PageLoaded();
        app.Settle();

        List<PageStep> steps = [.. app.Sent.Select(Deliver), .. ObserveSwitches(checkedState: false)];
        var at = app.Sent.Count;
        Assert.True((bool)app.PageAsks(101, "set-listening", new JsonObject { ["value"] = "true" })["accepted"]!);
        Assert.True((bool)app.PageAsks(102, "set-mode-sounds-silenced", new JsonObject { ["value"] = "false" })["accepted"]!);
        Assert.True((bool)app.PageAsks(103, "select-incoming-profile", new JsonObject { ["id"] = second.ProfileId })["accepted"]!);
        steps.AddRange(app.Sent.Skip(at).Select(Deliver));
        steps.AddRange(ObserveSwitches(checkedState: true));
        steps.Add(Inspect(new { verify = true, theme = theme == ThemeChoice.Light ? "light" : "dark" }));

        RunAtCssViewport(width, height, [.. steps], Contrast + ReadSwitches);
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void The_chooser_and_live_capture_show_a_measurable_microphone_level_in_each_theme(ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();
        var chooser = app.View.DeepClone();
        var revision = (long)chooser["microphoneMeter"]!["revision"]! + 1;
        chooser["microphoneMeter"]!["revision"] = revision;
        chooser["microphoneMeter"]!["chooserVisit"] = 1;

        var capture = chooser.DeepClone();
        capture["outgoing"]!["mode"] = "translating";
        capture["microphoneMeter"]!["revision"] = revision + 1;
        capture["microphoneMeter"]!["sessionRevision"] = revision + 1;
        capture["microphoneMeter"]!["chooserVisit"] = null;
        capture["microphoneMeter"]!["capturing"] = true;

        var page = RunAtCssViewport(800, 580, [.. app.Sent.Select(Deliver),
            Click("nav-audio-devices"), Deliver(chooser.ToJsonString()),
            Level(revision, 0.25), Inspect(new { id = "chooser-microphone-level", expected = 0.25 }),
            Level(revision, 0.75), Inspect(new { id = "chooser-microphone-level", expected = 0.75 }),
            Click("nav-session"), Deliver(capture.ToJsonString()),
            Level(revision + 1, 0.25), Inspect(new { id = "session-microphone-level", expected = 0.25 }),
            Level(revision + 1, 0.75), Inspect(new { id = "session-microphone-level", expected = 0.75 }),
        ], Contrast + """
            function inspectPage({ id, expected }) {
              const meter = document.getElementById(id);
              if (!meter || !isRenderedVisible(meter) || meter.min !== 0 || meter.max !== 1 || meter.value !== expected) {
                throw new Error(`#${id} should display ${expected} of its 0–1 range`);
              }
              const style = getComputedStyle(meter);
              const fill = style.getPropertyValue('--teal-fill');
              const themeFill = getComputedStyle(document.documentElement).getPropertyValue('--teal-fill');
              const track = style.getPropertyValue('--meter-track');
              if (id === 'chooser-microphone-level') {
                const card = getComputedStyle(meter.closest('.card')).backgroundColor;
                const edge = style.getPropertyValue('--meter-edge');
                if (!edge || contrast(luminance([edge]), luminance([card])) < 3) {
                  throw new Error('The empty Audio meter needs a visible outline against the card');
                }
              }
              if (fill !== themeFill || !track || contrast(luminance([fill]), luminance([track])) < 3) {
                throw new Error('#' + id + ' needs the shared teal fill and at least 3:1 contrast against its track');
              }
            }
            """);
        Assert.Contains(theme == ThemeChoice.Light ? "data-theme=\"light\"" : "data-theme=\"dark\"", page.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void Shipped_sheets_use_the_standard_metrics_and_omit_retired_controls()
    {
        var obsolete = new Regex(@"(?<![\w-])(?:\.(?:button|progress|banner-actions|btn-danger|level)(?![\w-])|\.level\s+\.bar(?![\w-])|\.banner\.(?:ok|info|warn)(?![\w-]))");
        var theme = File.ReadAllText(Path.Combine(PageFolder, "page.css"));
        var metrics = Regex.Matches(theme, @"(--(?:type-[\w-]+|icon-[\w-]+|radius(?:-[\w-]+)?)):\s*(\d+px);")
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value, StringComparer.Ordinal);
        List<string> remaining = [];
        foreach (var path in Directory.EnumerateFiles(PageFolder, "*.css"))
        {
            var css = Regex.Replace(File.ReadAllText(path), @"/\*.*?\*/", "", RegexOptions.Singleline);
            // The theme choices' small window is drawn at about a third of the window's scale, its corners with it.
            css = Regex.Replace(css, @"\.theme-swatch(?:::after)?\s*\{[^{}]*?border-radius\s*:\s*([^;{}]+)", swatch =>
            {
                Assert.True(swatch.Groups[1].Value.Trim() is "2px" or "4px", $"{Path.GetFileName(path)}: {swatch.Value}");
                return swatch.Value[..(swatch.Groups[1].Index - swatch.Index)] + "0";
            });

            foreach (var (name, size) in metrics)
            {
                css = css.Replace($"var({name})", size, StringComparison.Ordinal);
            }
            var sheet = Path.GetFileName(path);
            foreach (Match declaration in Regex.Matches(css, @"(?<![\w-])(font-size|font|border-radius)\s*:\s*([^;{}]+)"))
            {
                var property = declaration.Groups[1].Value;
                var value = declaration.Groups[2].Value.Trim();
                if (property == "border-radius")
                {
                    Assert.True(value is "0" or "6px" or "8px" or "12px" or "50%" or "999px",
                        $"{sheet}: {declaration.Value}");
                }
                else if (value != "inherit")
                {
                    Assert.Matches(@"(?:^|\s)(?:11|12|13|14|16|22)px(?:/|\s|$)", value);
                }
            }
            foreach (Match rule in Regex.Matches(css, @"(?:^|(?<=[{}]))\s*([^{};]+)\{([^{}]*)\}"))
            {
                var selector = rule.Groups[1].Value.Trim();
                if (Regex.IsMatch(selector, @"\.(?:icon|row-icon|i-chevron)(?![\w-])"))
                {
                    foreach (Match dimension in Regex.Matches(rule.Groups[2].Value, @"(?:^|;)\s*(?:width|height|--icon-size)\s*:\s*([^;]+)"))
                    {
                        Assert.True(dimension.Groups[1].Value.Trim() is "14px" or "16px" or "18px" or "var(--icon-size)",
                            $"{sheet}: {selector} uses {dimension.Value}");
                    }
                }
                if (!selector.StartsWith('@') && obsolete.IsMatch(selector))
                {
                    remaining.Add($"{Path.GetFileName(path)}: {selector}");
                }
            }
        }

        Assert.Empty(remaining);

        var sheets = string.Join("\n", Directory.EnumerateFiles(PageFolder, "*.css").Select(File.ReadAllText));
        var tracks = Regex.Matches(sheets, @"([^{}]+)::-webkit-meter-bar\s*\{([^}]+)\}");
        var track = Assert.Single(tracks, rule => rule.Groups[2].Value.Contains("background", StringComparison.Ordinal));
        Assert.Equal(".microphone-level meter", track.Groups[1].Value.Trim());
        Assert.Matches(@"background:\s*var\(--meter-track\)", track.Groups[2].Value);
        Assert.Matches(@"border:\s*1px solid var\(--meter-edge\)", track.Groups[2].Value);
        var fill = Assert.Single(Regex.Matches(sheets, @"([^{}]+)::-webkit-meter-optimum-value\s*\{([^}]+)\}"));
        Assert.Equal(".microphone-level meter", fill.Groups[1].Value.Trim());
        Assert.Matches(@"background:\s*var\(--teal-fill\)", fill.Groups[2].Value);
    }

    private static IEnumerable<PageStep> VisitViews() =>
        Views.SelectMany(view => new[] { Click("nav-" + view), Inspect(view) });

    private static IEnumerable<PageStep> ObserveSwitches(bool checkedState) =>
    [
        Click("nav-incoming"), Inspect(new { id = "listening", checkedState }),
        Click("nav-hotkeys"), Inspect(new { id = "mode-sounds-switch", checkedState }),
        Click("nav-profiles"), Inspect(new { id = "separate-incoming-toggle", checkedState }),
        Click("profile-chip"), Inspect(new { id = "profile-menu-separate", checkedState }), Click("profile-chip"),
    ];

    private static PageStep Level(long revision, double peak) => Deliver(new JsonObject
    {
        ["type"] = WindowMessages.MicrophoneLevelType,
        ["revision"] = revision,
        ["peak"] = peak,
    }.ToJsonString());

    private const string ReadScales = """
        function inspectPage(view) {
          const id = view === 'profile menu' ? 'profile-menu' : view.endsWith('Session') ? 'session-view' : view + '-view';
          const panel = document.getElementById(id);
          if (!panel || !isRenderedVisible(panel)) {
            throw new Error(`Navigation did not show ${view}`);
          }
          for (const el of document.querySelectorAll('body *')) {
            if (!isRenderedVisible(el)) continue;
            const style = getComputedStyle(el);
            const box = el.getBoundingClientRect();
            const example = `${view}: ${el.id ? '#' + el.id : el.localName + (el.classList.length ? '.' + el.classList[0] : '')}`;
            const hasText = [...el.childNodes].some(node => node.nodeType === Node.TEXT_NODE && node.textContent.trim())
              || el.matches('select, textarea, input:not([type=checkbox], [type=range], [type=radio])');
            if (hasText && !['11px', '12px', '13px', '14px', '16px', '22px'].includes(style.fontSize)) {
              throw new Error(example + ' uses text size ' + style.fontSize);
            }
            if (el.matches('.icon:not(.empty-icon)') && (![14, 16, 18].includes(box.width) || box.width !== box.height)) {
              throw new Error(example + ' uses icon size ' + box.width + ' × ' + box.height);
            }
          }
        }
        """;

    private const string ReadSpacing = """
        const pages = new Map();
        const cards = new Map();
        function inspectPage(view) {
          if (view === 'verify') {
            const errors = [];
            compare(pages, 'page', errors);
            compare(cards, 'card', errors);
            if (errors.length) throw new Error(errors.join('\n'));
            return;
          }

          const panel = document.getElementById(view + '-view');
          if (!panel || !isRenderedVisible(panel)) throw new Error(`Navigation did not show ${view}`);
          const page = panel.querySelector('.page');
          if (!page || !isRenderedVisible(page)) throw new Error(`${view} has no rendered page body`);
          pages.set(view, getComputedStyle(page).padding);

          const visibleCards = [...panel.querySelectorAll('.card')]
            .filter(isRenderedVisible);
          if (!visibleCards.length) throw new Error(`${view} has no rendered cards`);
          if (view === 'voices' && !visibleCards.some(card => card.matches('.voice-language'))) {
            throw new Error('Voices needs a rendered language card to compare with the other cards');
          }
          for (const [index, card] of visibleCards.entries()) {
            const padding = getComputedStyle(card).padding;
            if (padding === '0px') throw new Error(`${view} card ${index + 1} has no padding`);
            cards.set(`${view} card ${index + 1}`, padding);
          }
        }

        function compare(readings, property, errors) {
          if (new Set(readings.values()).size !== 1) {
            errors.push(`Expected shared ${property} padding: ` + [...readings].map(([view, padding]) => `${view}: ${padding}`).join('; '));
          }
        }
        """;

    private const string ReadSwitches = """
        const switchErrors = [];
        const sizes = new Map();
        const positions = new Map();
        function inspectPage({ id, checkedState, verify, theme }) {
          if (verify) {
            if (document.documentElement.dataset.theme !== theme) switchErrors.push(`Expected ${theme} theme`);
            for (const [control, endpoints] of positions) {
              if (!(endpoints[1] > endpoints[0])) switchErrors.push(`#${control} thumb should move right when switched on`);
            }
            for (const [control, size] of sizes) {
              // Session's switches keep their full size in both of the side cards' forms, 24 px tall to the pointer.
              const expected = '40 × 24';
              if (size !== expected) {
                switchErrors.push(`#${control} is ${size}; expected ${expected}`);
              }
            }
            if (switchErrors.length) throw new Error(switchErrors.join('\n'));
            return;
          }

          const control = document.getElementById(id);
          const track = control?.matches('.switch-track') ? control
            : (control?.querySelector('.switch-track') ?? control?.nextElementSibling);
          const label = `#${id} ${checkedState ? 'on' : 'off'}`;
          if (!track || !isRenderedVisible(track) || control.disabled) {
            switchErrors.push(`${label} must have an enabled, rendered switch track`);
            return;
          }
          const state = control instanceof HTMLInputElement ? control.checked : control.getAttribute('aria-checked') === 'true';
          if (state !== checkedState) switchErrors.push(`${label} has the wrong checked state`);
          if (!track.matches('.switch-track')) switchErrors.push(`${label} does not use the shared switch`);

          const style = getComputedStyle(track);
          const box = track.getBoundingClientRect();
          const size = `${box.width} × ${box.height}`;
          if (checkedState && sizes.get(id) !== size) switchErrors.push(`${label} changed size when toggled`);
          sizes.set(id, size);

          // Measure the final CSS state even when both host updates occur in one browser turn.
          track.getAnimations({ subtree: true }).filter(animation => animation instanceof CSSTransition)
            .forEach(transition => transition.finish());
          const thumb = getComputedStyle(track, '::after');
          const offset = thumb.transform === 'none' ? 0 : new DOMMatrixReadOnly(thumb.transform).m41;
          const thumbLeft = parseFloat(thumb.left) + offset;
          const inset = parseFloat(style.borderLeftWidth) + 2;
          const expectedLeft = checkedState ? box.width - inset - parseFloat(thumb.width) : inset;
          if (Math.abs(thumbLeft + parseFloat(style.borderLeftWidth) - expectedLeft) > 0.1) {
            switchErrors.push(label + ' thumb is at the wrong end or crosses the track border');
          }
          const endpoints = positions.get(id) ?? [];
          endpoints[Number(checkedState)] = parseFloat(thumb.left) + offset;
          positions.set(id, endpoints);

          const backgrounds = [];
          for (let parent = track.parentElement; parent; parent = parent.parentElement) {
            backgrounds.unshift(getComputedStyle(parent).backgroundColor);
          }
          const outside = luminance(backgrounds);
          const fill = luminance([...backgrounds, style.backgroundColor]);
          const edge = luminance(style.backgroundClip === 'padding-box'
            ? [...backgrounds, style.borderTopColor] : [...backgrounds, style.backgroundColor, style.borderTopColor]);
          const boundary = Math.max(contrast(fill, outside),
            style.borderTopStyle !== 'none' && parseFloat(style.borderTopWidth) > 0 ? contrast(edge, outside) : 1);
          if (boundary < 3) switchErrors.push(`${label} boundary against the surrounding surface is ${boundary.toFixed(2)}:1; expected 3:1`);
          if (thumb.content === 'none' || parseFloat(thumb.width) <= 0
              || luminance([...backgrounds, style.backgroundColor, thumb.backgroundColor]) === fill) {
            switchErrors.push(`${label} needs a visible thumb`);
          }
        }

        """;

    private const string Contrast = """
        const pixel = document.createElement('canvas');
        pixel.width = pixel.height = 1;
        const paint = pixel.getContext('2d', { willReadFrequently: true });

        function luminance(layers) {
          paint.clearRect(0, 0, 1, 1);
          for (const color of layers) {
            paint.fillStyle = color;
            paint.fillRect(0, 0, 1, 1);
          }
          const rgb = paint.getImageData(0, 0, 1, 1).data;
          if (rgb[3] !== 255) throw new Error('The colors need an opaque backing surface');
          const [r, g, b] = [...rgb].slice(0, 3).map(channel => channel / 255)
            .map(channel => channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4);
          return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        function contrast(first, second) {
          return (Math.max(first, second) + 0.05) / (Math.min(first, second) + 0.05);
        }
        """;
}
