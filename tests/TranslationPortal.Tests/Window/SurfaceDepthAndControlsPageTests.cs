using System.Text.Json;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Card elevation, calmer resting borders with preserved operable contrast, quiet borderless-until-hover entry Copy,
/// and quiet pill unset hotkey chips in both themes (G11, G18, G32). Through the composed app and headless Edge with
/// real pointer and keyboard input.
/// </summary>
public sealed class SurfaceDepthAndControlsPageTests
{
    private static readonly string[] AllViews =
    [
        "nav-session", "nav-profiles", "nav-engines", "nav-audio-devices",
        "nav-outgoing", "nav-incoming", "nav-hotkeys", "nav-voices", "nav-general",
    ];

    [Theory]
    [InlineData(ThemeChoice.Dark, 1280, 800)]
    [InlineData(ThemeChoice.Light, 1280, 800)]
    [InlineData(ThemeChoice.Dark, 800, 580)]
    [InlineData(ThemeChoice.Light, 800, 580)]
    public void Cards_and_surfaces_cast_themed_shadows_inside_scroll_owners_without_clipping_or_added_scroll(
        ThemeChoice theme, int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.CreateProfile("Second profile", Language.MandarinChinese, Language.English, "").IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        List<PageStep> steps = [.. app.Sent.Select(Deliver)];
        foreach (var nav in AllViews)
        {
            steps.Add(Click(nav));
            steps.Add(NoHorizontalOverflow());
            steps.Add(Inspect(new { op = "shadows", nav }));
        }

        // Engines' Compare all table carries the same card elevation without clipping.
        steps.Add(Click("nav-engines"));
        steps.Add(Click("compare-engines"));
        steps.Add(NoHorizontalOverflow());
        steps.Add(Inspect(new { op = "shadows", nav = "compare-engines" }));

        RunAtCssViewport(width, height, [.. steps], ShadowInspection);
    }

    [Theory]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.Light)]
    public void Resting_control_borders_are_calmer_than_active_edges_hold_contrast_and_lift_on_hover(ThemeChoice theme)
    {
        var themeName = theme == ThemeChoice.Light ? "light" : "dark";
        var faults = OperateAtCssViewport(1280, 800, ControlCensus.Setup("live", themeName), BorderInspection, page =>
        {
            page.ReduceMotion();
            var errors = page.Evaluate<List<string>>("tpSurface.checkTokensAndRest()");
            // Check resting borders across every view and verify disabled controls stay weaker than resting ones.
            foreach (var (nav, selector) in new[]
            {
                ("nav-session", "#empty-conversation"),
                ("nav-session", "#engine-chip"),
                ("nav-session", ".mode"),
                ("nav-profiles", "#active-profile-outgoing"),
                ("nav-engines", "#compare-engines"),
                ("nav-audio-devices", "#microphone-choice"),
                ("nav-outgoing", ".choice:not(.is-selected)"),
                ("nav-outgoing", ".stepper-input"),
                ("nav-incoming", ".stepper-input"),
                ("nav-hotkeys", ".hotkey"),
                ("nav-voices", ".voice-language-choice:not([aria-pressed=\"true\"])"),
                ("nav-general", "#export-settings"),
            })
            {
                page.Evaluate<bool>($"document.getElementById('{nav}').click(); true");
                var rest = page.Evaluate<string>($"getComputedStyle(document.querySelector({JsonSerializer.Serialize(selector)})).borderTopColor");
                var edgeRest = page.Evaluate<string>("tpSurface.tokenColor('--edge-rest')");
                if (rest != edgeRest)
                {
                    errors.Add($"{theme} {nav} {selector} rest border was {rest}, expected --edge-rest ({edgeRest})");
                }
            }

            // Operate a real pointer over a resting button, header chip, and choice card to verify hover strengthens the edge.
            foreach (var (nav, selector) in new[]
            {
                ("nav-session", "#empty-conversation"),
                ("nav-session", "#engine-chip"),
                ("nav-outgoing", ".choice:not(.is-selected)"),
            })
            {
                page.Evaluate<bool>($"document.getElementById('{nav}').click(); true");
                var rest = page.Evaluate<string>($"getComputedStyle(document.querySelector({JsonSerializer.Serialize(selector)})).borderTopColor");
                var pt = page.Evaluate<double[]>($"(() => {{ const r = document.querySelector({JsonSerializer.Serialize(selector)}).getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; }})()");
                page.Move(pt[0], pt[1]);
                var hovered = page.Evaluate<string>($"getComputedStyle(document.querySelector({JsonSerializer.Serialize(selector)})).borderTopColor");
                page.Move(1, 1);
                var edge = page.Evaluate<string>("tpSurface.tokenColor('--edge')");
                var edgeRest = page.Evaluate<string>("tpSurface.tokenColor('--edge-rest')");
                if (rest != edgeRest)
                {
                    errors.Add($"{theme} {selector} rest border was {rest}, expected --edge-rest ({edgeRest})");
                }

                if (hovered != edge)
                {
                    errors.Add($"{theme} {selector} hover border was {hovered}, expected --edge ({edge})");
                }
            }

            // Selected Voices "More voice languages" dropdown keeps its teal border under hover (never overridden to --edge).
            page.Evaluate<bool>("document.getElementById('nav-voices').click(); true");
            var othersPt = page.Evaluate<double[]?>("""
                (() => {
                  const sel = document.querySelector('.voice-language-others');
                  if (!sel || sel.options.length < 2) return null;
                  sel.value = sel.options[1].value;
                  sel.dispatchEvent(new Event('change', { bubbles: true }));
                  const r = sel.getBoundingClientRect();
                  return [r.left + r.width / 2, r.top + r.height / 2];
                })()
                """);
            if (othersPt is not null)
            {
                page.Move(othersPt[0], othersPt[1]);
                var hoveredOthers = page.Evaluate<string>("getComputedStyle(document.querySelector('.voice-language-others.is-active')).borderTopColor");
                page.Move(1, 1);
                var teal = page.Evaluate<string>("tpSurface.tokenColor('--teal')");
                if (hoveredOthers != teal)
                {
                    errors.Add($"{theme} active .voice-language-others hover border was {hoveredOthers}, expected --teal ({teal})");
                }
            }

            // A disabled control on Session (#cancel at rest) is weaker than a resting enabled control.
            page.Evaluate<bool>("document.getElementById('nav-session').click(); true");
            var disabledOpacity = page.Evaluate<double>("parseFloat(getComputedStyle(document.getElementById('cancel')).opacity)");
            var enabledOpacity = page.Evaluate<double>("parseFloat(getComputedStyle(document.getElementById('empty-conversation')).opacity)");
            if (!(disabledOpacity < enabledOpacity))
            {
                errors.Add($"{theme} disabled #cancel opacity ({disabledOpacity}) is not weaker than enabled ({enabledOpacity})");
            }

            // General's On this PC passive row divider uses --border, not --edge.
            page.Evaluate<bool>("document.getElementById('nav-general').click(); true");
            var divider = page.Evaluate<string>("getComputedStyle(document.querySelector('.on-this-pc-card .toggle-row + .toggle-row')).borderTopColor");
            var border = page.Evaluate<string>("tpSurface.tokenColor('--border')");
            if (divider != border)
            {
                errors.Add($"{theme} General On this PC divider was {divider}, expected --border ({border})");
            }

            return errors;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [InlineData(ThemeChoice.Dark, 1280, 800)]
    [InlineData(ThemeChoice.Light, 1280, 800)]
    [InlineData(ThemeChoice.Dark, 800, 580)]
    [InlineData(ThemeChoice.Light, 800, 580)]
    public void Entry_copy_is_visible_and_borderless_at_rest_shows_border_on_entry_hover_and_focus_and_opens_its_menu(
        ThemeChoice theme, int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();
        var entry = new TranscriptEntry(1, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right",
            UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);

        var faults = OperateAtCssViewport(width, height,
            [.. app.Sent.Select(Deliver), Deliver(WindowMessages.Entry(entry))],
            BorderInspection,
            page =>
            {
                page.ReduceMotion();
                var errors = new List<string>();
                page.Move(1, 1);
                var rest = page.Evaluate<CopySnapshot>("tpSurface.copyState('entry-1-copy')");
                if (rest.Opacity != "1" || rest.Visibility != "visible" || rest.Width < 24 || rest.Height < 24)
                {
                    errors.Add($"Rest Copy not visible or under 24 px: {rest}");
                }

                if (rest.Border != "rgba(0, 0, 0, 0)")
                {
                    errors.Add($"Rest Copy drew a border: {rest.Border}");
                }

                // Hovering anywhere on the entry (its translated text, away from Copy) reveals Copy's border.
                var rowPt = page.Evaluate<double[]>("(() => { const r = document.getElementById('entry-1-translated').getBoundingClientRect(); return [r.left + 8, r.top + r.height / 2]; })()");
                page.Move(rowPt[0], rowPt[1]);
                var entryHover = page.Evaluate<CopySnapshot>("tpSurface.copyState('entry-1-copy')");
                if (entryHover.Border == "rgba(0, 0, 0, 0)" || entryHover.BorderContrast < 3.0)
                {
                    errors.Add($"Entry hover did not show legible Copy border: {entryHover}");
                }

                // Leaving the entry hides the border again.
                page.Move(1, 1);
                var left = page.Evaluate<CopySnapshot>("tpSurface.copyState('entry-1-copy')");
                if (left.Border != "rgba(0, 0, 0, 0)")
                {
                    errors.Add($"Copy kept its border after pointer left entry: {left.Border}");
                }

                // Reaching Copy by real keyboard Tab shows its border, and Enter opens its Copy menu.
                var reached = false;
                for (var tab = 0; tab < 80 && !reached; tab++)
                {
                    page.Key("Tab", 0x09);
                    reached = page.Evaluate<bool>("document.activeElement?.id === 'entry-1-copy'");
                }

                if (!reached)
                {
                    errors.Add("Tab never reached #entry-1-copy");
                    return errors;
                }

                var focused = page.Evaluate<CopySnapshot>("tpSurface.copyState('entry-1-copy')");
                if (focused.Border == "rgba(0, 0, 0, 0)" || focused.BorderContrast < 3.0)
                {
                    errors.Add($"Keyboard focus did not show legible Copy border: {focused}");
                }

                page.KeyWithText("Enter", 0x0D, "\r");
                if (page.Evaluate<bool>("document.getElementById('entry-1-copy-menu').hidden"))
                {
                    errors.Add("Enter on #entry-1-copy did not open its menu");
                }

                page.Key("Escape", 0x1B);
                if (!page.Evaluate<bool>("document.getElementById('entry-1-copy-menu').hidden"))
                {
                    errors.Add("Escape did not close #entry-1-copy-menu");
                }

                // Pointer press on Copy opens the menu as well.
                var copyPt = page.Evaluate<double[]>("(() => { const r = document.getElementById('entry-1-copy').getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()");
                page.Move(copyPt[0], copyPt[1]);
                page.Press(copyPt[0], copyPt[1]);
                page.Release(copyPt[0], copyPt[1]);
                if (page.Evaluate<bool>("document.getElementById('entry-1-copy-menu').hidden"))
                {
                    errors.Add("Pointer click on #entry-1-copy did not open its menu");
                }

                return errors;
            });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [InlineData(ThemeChoice.Dark, 1280, 800)]
    [InlineData(ThemeChoice.Light, 1280, 800)]
    [InlineData(ThemeChoice.Dark, 800, 580)]
    [InlineData(ThemeChoice.Light, 800, 580)]
    public void Unset_key_chips_are_quiet_pills_not_dashed_and_open_assign_on_click_and_Enter_while_assigned_chips_stay_unchanged(
        ThemeChoice theme, int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        // Keep off assigned beside unset cancel and incoming so both kinds sit side by side.
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], BorderInspection, page =>
        {
            page.ReduceMotion();
            var errors = new List<string>();
            var assigned = page.Evaluate<AssignedChipInfo>("""
                (() => {
                  const chip = document.querySelector('.keys-line [data-assign-hotkey="off"]');
                  if (!chip || !chip.classList.contains('key-assigned') || !chip.querySelector('.kbd')) {
                    return { present: false, background: '', borderStyle: '', height: 0 };
                  }
                  const s = getComputedStyle(chip);
                  return { present: true, background: s.backgroundColor, borderStyle: s.borderTopStyle, height: chip.getBoundingClientRect().height };
                })()
                """);
            if (!assigned.Present || assigned.Background != "rgba(0, 0, 0, 0)" || assigned.BorderStyle != "none" || assigned.Height < 24)
            {
                errors.Add($"Assigned chip changed look or height: {assigned}");
            }

            foreach (var hotkey in new[] { "cancel", "incoming" })
            {
                var info = page.Evaluate<ChipInfo>($$"""
                    (() => {
                      const chip = document.querySelector('.keys-line [data-assign-hotkey="{{hotkey}}"]');
                      chip.scrollIntoView({ block: 'nearest' });
                      const s = getComputedStyle(chip);
                      const r = chip.getBoundingClientRect();
                      return {
                        isUnset: chip.classList.contains('key-unset'),
                        borderStyle: s.borderTopStyle,
                        radius: parseFloat(s.borderTopLeftRadius),
                        height: r.height,
                        edgeContrastOnFill: tpSurface.contrastTokens(s.borderTopColor, s.backgroundColor),
                        edgeContrastOnCard: tpSurface.contrastTokens(s.borderTopColor, tpSurface.tokenColor('--surface')),
                        x: r.left + r.width / 2,
                        y: r.top + r.height / 2,
                        look: [s.backgroundColor, s.backgroundImage, s.borderTopColor, s.color].join('|')
                      };
                    })()
                    """);
                if (!info.IsUnset || info.BorderStyle != "solid" || info.Radius < 12 || info.Height < 24
                    || info.EdgeContrastOnFill < 3.0 || info.EdgeContrastOnCard < 3.0)
                {
                    errors.Add($"{hotkey} unset chip is not a >=24px legible solid pill: {info}");
                }

                page.Move(info.X, info.Y);
                var hovered = page.Evaluate<string>($$"""
                    (() => {
                      const s = getComputedStyle(document.querySelector('.keys-line [data-assign-hotkey="{{hotkey}}"]'));
                      return [s.backgroundColor, s.backgroundImage, s.borderTopColor, s.color].join('|');
                    })()
                    """);
                page.Press(info.X, info.Y);
                var pressed = page.Evaluate<string>($$"""
                    (() => {
                      const s = getComputedStyle(document.querySelector('.keys-line [data-assign-hotkey="{{hotkey}}"]'));
                      return [s.backgroundColor, s.backgroundImage, s.borderTopColor, s.color].join('|');
                    })()
                    """);
                page.Move(1, 1);
                page.Release(1, 1);
                if (hovered == info.Look || pressed == hovered)
                {
                    errors.Add($"{hotkey} unset chip lost hover or press look: rest={info.Look} hover={hovered} press={pressed}");
                }
            }

            // Real pointer click on cancel unset chip opens Hotkeys & sounds waiting for cancel.
            var cancelPt = page.Evaluate<double[]>("(() => { const c = document.querySelector('.keys-line [data-assign-hotkey=\"cancel\"]'); c.scrollIntoView({ block: 'nearest' }); const r = c.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()");
            page.Move(cancelPt[0], cancelPt[1]);
            page.Press(cancelPt[0], cancelPt[1]);
            page.Release(cancelPt[0], cancelPt[1]);
            if (page.Evaluate<bool>("document.getElementById('hotkeys-view').hidden")
                || !page.Evaluate<bool>("document.getElementById('cancel-hotkey-box').classList.contains('is-recording')"))
            {
                errors.Add("Clicking unset cancel chip did not open Hotkeys & sounds waiting for cancel");
            }

            return errors;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));

        // Keyboard Enter on an unset chip opens Hotkeys & sounds waiting for that hotkey.
        var enterOpened = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.Evaluate<bool>("(() => { const c = document.querySelector('.keys-line [data-assign-hotkey=\"incoming\"]'); c.scrollIntoView({ block: 'nearest' }); c.focus(); return true; })()");
            page.KeyWithText("Enter", 0x0D, "\r");
            return !page.Evaluate<bool>("document.getElementById('hotkeys-view').hidden")
                && page.Evaluate<bool>("document.getElementById('incoming-hotkey-box').classList.contains('is-recording')");
        });
        Assert.True(enterOpened, "Enter on unset incoming chip did not open Hotkeys & sounds waiting for incoming");
    }

    [Fact]
    public void Unset_pill_beside_a_long_assigned_cancel_shortcut_fits_800x580_without_side_scrolling()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Keyboard.KeyNames[(0x1D, false, 0)] = "Ctrl";
        app.Keyboard.KeyNames[(0x44, false, 0)] = "F10";
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Cancel, Hotkey.FromScanCode(0x44, false, HotkeyModifiers.Ctrl)).IsSaved);
        app.PageLoaded();
        app.Settle();

        RunAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), NoHorizontalOverflow(), Inspect(true)], """
            function inspectPage() {
              const side = document.querySelector('.side');
              if (side.scrollHeight > side.clientHeight + 1)
                throw new Error('Side column scrolled at 800x580 with unset Off pill and Ctrl+F10 Cancel: ' + side.scrollHeight + ' > ' + side.clientHeight);
            }
            """);
    }

    private const string ShadowInspection = """
        function inspectPage({ nav }) {
          const shown = el => Boolean(el) && !el.closest('[hidden]') && el.getClientRects().length > 0;
          const surfaces = [...document.querySelectorAll('.card, .list, .transcript-pane, .side-card, .engine-comparison')].filter(shown);
          if (surfaces.length === 0) throw new Error(nav + ': no visible card surfaces found');
          for (const el of surfaces) {
            const style = getComputedStyle(el);
            // A real elevation shadow has a non-zero blur radius (a 0px-blur selection ring alone does not satisfy elevation).
            const hasBlurShadow = style.boxShadow && style.boxShadow !== 'none'
              && /\b-?\d+(?:\.\d+)?px\s+-?\d+(?:\.\d+)?px\s+[1-9]\d*(?:\.\d+)?px/.test(style.boxShadow);
            if (!hasBlurShadow) {
              throw new Error(nav + ': ' + (el.id || el.className) + ' has no blurred elevation shadow: ' + style.boxShadow);
            }
            const scroller = el.closest('.page, .side');
            if (scroller) {
              const s = getComputedStyle(scroller);
              if (parseFloat(s.paddingTop) < 2 || parseFloat(s.paddingBottom) < 6 || parseFloat(s.paddingLeft) < 4 || parseFloat(s.paddingRight) < 4) {
                throw new Error(nav + ': scroll owner ' + scroller.className + ' lacks shadow padding: ' + s.padding);
              }
              if (scroller.scrollWidth > scroller.clientWidth + 1) {
                throw new Error(nav + ': scroll owner ' + scroller.className + ' gained sideways scroll');
              }
            }
          }
          if (nav === 'nav-session') {
            const side = document.querySelector('.side');
            if (side.scrollHeight > side.clientHeight + 1) {
              throw new Error('Session .side gained a vertical scrollbar: ' + side.scrollHeight + ' > ' + side.clientHeight);
            }
          }
        }
        """;

    private const string BorderInspection = """
        window.tpSurface = (() => {
          function tokenColor(name) {
            const el = document.createElement('span');
            el.style.color = 'var(' + name + ')';
            document.body.append(el);
            const c = getComputedStyle(el).color;
            el.remove();
            return c;
          }
          function rgb(text) {
            const m = text.match(/[\d.]+/g).map(Number);
            return [m[0], m[1], m[2], m.length > 3 ? m[3] : 1];
          }
          function composite(fg, bg) {
            const a = fg[3];
            return [fg[0] * a + bg[0] * (1 - a), fg[1] * a + bg[1] * (1 - a), fg[2] * a + bg[2] * (1 - a), 1];
          }
          function channel(v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }
          function lum(c) { return 0.2126 * channel(c[0]) + 0.7152 * channel(c[1]) + 0.0722 * channel(c[2]); }
          function contrast(a, b) {
            const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x);
            return (hi + 0.05) / (lo + 0.05);
          }
          function contrastTokens(fgCss, bgCss) {
            const bg = rgb(bgCss);
            return contrast(composite(rgb(fgCss), bg), bg);
          }
          function checkTokensAndRest() {
            const errors = [];
            const edge = rgb(tokenColor('--edge'));
            const edgeRest = rgb(tokenColor('--edge-rest'));
            if (JSON.stringify(edge) === JSON.stringify(edgeRest)) errors.push('--edge-rest equals --edge');
            for (const surface of ['--bg', '--surface', '--surface-2']) {
              const s = rgb(tokenColor(surface));
              const restRatio = contrast(edgeRest, s);
              const activeRatio = contrast(edge, s);
              if (restRatio < 3.0) errors.push('--edge-rest on ' + surface + ' is ' + restRatio.toFixed(2) + ':1 (< 3.0:1)');
              if (!(restRatio < activeRatio)) errors.push('--edge-rest (' + restRatio.toFixed(2) + ') is not calmer than --edge (' + activeRatio.toFixed(2) + ') on ' + surface);
            }
            return errors;
          }
          function copyState(id) {
            const el = document.getElementById(id), s = getComputedStyle(el), r = el.getBoundingClientRect();
            const pane = rgb(getComputedStyle(document.getElementById('session-view')).backgroundColor), b = rgb(s.borderTopColor);
            return { opacity: s.opacity, visibility: s.visibility, width: r.width, height: r.height, border: s.borderTopColor, borderContrast: b[3] > 0 ? contrast(composite(b, pane), pane) : 0 };
          }
          return { tokenColor, contrastTokens, checkTokensAndRest, copyState };
        })();
        """;

    private sealed record CopySnapshot(string Opacity, string Visibility, double Width, double Height, string Border, double BorderContrast);
    private sealed record AssignedChipInfo(bool Present, string Background, string BorderStyle, double Height);
    private sealed record ChipInfo(bool IsUnset, string BorderStyle, double Radius, double Height, double EdgeContrastOnFill, double EdgeContrastOnCard, double X, double Y, string Look);
}
