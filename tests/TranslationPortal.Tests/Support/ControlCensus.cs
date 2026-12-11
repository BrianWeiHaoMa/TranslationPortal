using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Every visible control on every view, in the setups a user meets them in: <i>live</i> (Session's fullest state, two
/// voiced entries, translating) and <i>first-run</i> (nothing present, nothing chosen). <see cref="Inspection"/> is
/// page script that finds them, measures their pointer boxes and hit tests, and reads their looks; the checks drive the
/// pointer through <see cref="PointerSession"/>.
/// </summary>
internal static class ControlCensus
{
    /// <summary>Each view's rail item, then its Settings tab where it has one.</summary>
    public static readonly string[][] Views =
    [
        ["nav-session"], ["nav-profiles"], ["nav-engines"], ["nav-audio-devices"],
        ["nav-settings", "nav-outgoing"], ["nav-settings", "nav-incoming"], ["nav-settings", "nav-hotkeys"],
        ["nav-settings", "nav-voices"], ["nav-settings", "nav-general"],
    ];

    public static readonly string[] Setups = ["live", "first-run"];

    /// <summary>The setup's page steps, its view shown in <paramref name="theme"/>.</summary>
    public static PageStep[] Setup(string setup, string theme)
    {
        using var rig = new AppRig();
        if (setup == "live")
        {
            var states = SessionFitStates.Fullest(rig);
            var view = states.View();
            view["theme"]!["shown"] = theme;
            TranscriptEntry[] entries =
            [
                new(1, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null,
                    TimeSpan.FromMilliseconds(1234), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English),
                new(2, 4, Direction.Incoming, "Nice, let's push now", "いいね、今行こう", UtteranceOutcome.Voiced, null,
                    TimeSpan.FromMilliseconds(2200), RecognizedLanguage: Language.English, TranslatedLanguage: Language.Japanese),
            ];
            return [.. rig.Sent.Select(Deliver), Deliver(states.Hotkeys()), Deliver(view.ToJsonString()), .. entries.Select(entry => Deliver(WindowMessages.Entry(entry)))];
        }

        rig.PageLoaded();
        var firstRun = rig.View.DeepClone().AsObject();
        firstRun["theme"]!["shown"] = theme;
        return [.. rig.Sent.Select(Deliver), Deliver(firstRun.ToJsonString())];
    }

    /// <summary>Shows <paramref name="view"/> as a click on its rail item and tab does.</summary>
    public static string Open(string[] view) =>
        string.Join(";", view.Select(id => $"document.getElementById('{id}').click()")) + ";tpCensus.settle()";

    /// <summary>
    /// <c>tpCensus.controls()</c>: each visible control whose centre is in view, with its key, family, pointer box, the
    /// element a hit test at its centre returns, and whether it is disabled. <c>tpCensus.look(key)</c>: the computed look
    /// of a control's drawn element and its text's contrast on what lies under it. <c>tpCensus.quiet()</c> stops the
    /// page acting on the browser's own presses and transitions running while looks are read; <c>tpCensus.neutral()</c> is a point over no
    /// control.
    /// </summary>
    public const string Inspection = """
        window.tpCensus = (() => {
          const selector = 'button, input:not([type="hidden"]), select, textarea, a[href], [role="button"], [role="switch"], [role="tab"], [role^="menuitem"]';
          const families = [
            ['rail item', '.rail button'], ['segment', '.seg'], ['choice card', '.choice'], ['switch', '.switch-track, .switch-input'],
            ['slider', 'input[type="range"]'], ['chip', '.chip'], ['menu item', '.menu-item'], ['entry button', '.entry-copy, button.delay'],
            ['tab', '.tab'], ['button', '.btn, .info-button, .btn-step, .key-unset, .key-assigned, .link-button'],
          ];
          const keys = new Map();
          const familyOf = element => (families.find(([, match]) => element.matches(match)) || [''])[0];
          const drawn = element => element.matches('.switch-input') ? element.nextElementSibling : element;
          const shown = element => element.getClientRects().length > 0 && getComputedStyle(element).visibility === 'visible'
            && !element.closest('[inert]') && getComputedStyle(drawn(element)).visibility === 'visible';
          function keyOf(element) {
            if (element.id) return '#' + element.id;
            const holder = element.closest('[id]');
            const kind = element.tagName.toLowerCase() + [...element.classList].map(name => '.' + name).join('');
            const same = [...(holder || document).querySelectorAll(kind)];
            return (holder ? '#' + holder.id + ' ' : '') + kind + '[' + same.indexOf(element) + ']';
          }
          function clip(element) {
            const box = element.getBoundingClientRect();
            let left = Math.max(box.left, 0), top = Math.max(box.top, 0), right = Math.min(box.right, innerWidth), bottom = Math.min(box.bottom, innerHeight);
            for (let above = element.parentElement; above; above = above.parentElement) {
              const style = getComputedStyle(above);
              if (/(auto|scroll|hidden|clip)/.test(style.overflowX + ' ' + style.overflowY)) {
                const outer = above.getBoundingClientRect();
                left = Math.max(left, outer.left); top = Math.max(top, outer.top); right = Math.min(right, outer.right); bottom = Math.min(bottom, outer.bottom);
              }
            }
            return { left, top, right, bottom };
          }
          function controls() {
            keys.clear();
            const found = [];
            for (const element of document.querySelectorAll(selector)) {
              if (!shown(element)) continue;
              const box = element.getBoundingClientRect();
              const x = box.left + box.width / 2, y = box.top + box.height / 2;
              const seen = clip(element);
              if (x < seen.left || x > seen.right || y < seen.top || y > seen.bottom) continue;
              const key = keyOf(element);
              keys.set(key, element);
              if (still) drawn(element).style.transition = 'none';
              const hit = document.elementFromPoint(x, y);
              const hitsItself = !!hit && (hit === element || element.contains(hit) || (element.labels && [...element.labels].some(label => label.contains(hit))));
              found.push({
                key, family: familyOf(element), x, y, width: box.width, height: box.height,
                left: box.left, top: box.top, right: box.right, bottom: box.bottom,
                hit: hitsItself ? key : (hit ? keyOf(hit) : 'nothing'),
                disabled: element.disabled === true || element.getAttribute('aria-disabled') === 'true',
                selected: element.getAttribute('aria-current') === 'page' || element.getAttribute('aria-pressed') === 'true' || element.classList.contains('is-selected'),
              });
            }
            return found;
          }
          function rgba(text) {
            const parts = (text.match(/rgba?\(([^)]*)\)/) || [])[1];
            if (!parts) return null;
            const [r, g, b, a = 1] = parts.split(/[ ,\/]+/).filter(Boolean).map(Number);
            return [r, g, b, a];
          }
          const over = (top, under) => top ? [0, 1, 2].map(i => top[i] * top[3] + under[i] * (1 - top[3])).concat(1) : under;
          function layers(element) {
            const style = getComputedStyle(element);
            let colour = rgba(style.backgroundColor);
            const image = (style.backgroundImage.match(/^linear-gradient\((rgba?\([^)]*\)), (rgba?\([^)]*\))\)/) || []);
            return [colour && colour[3] > 0 ? colour : null, image[1] && image[1] === image[2] ? rgba(image[1]) : null];
          }
          function under(element) {
            const chain = [];
            for (let at = element; at; at = at.parentElement) chain.unshift(at);
            let colour = [255, 255, 255, 1];
            for (const at of chain) {
              const opacity = Number(getComputedStyle(at).opacity);
              for (const layer of layers(at)) if (layer) colour = over([layer[0], layer[1], layer[2], layer[3] * opacity], colour);
            }
            return colour;
          }
          const luminance = c => 0.2126 * channel(c[0]) + 0.7152 * channel(c[1]) + 0.0722 * channel(c[2]);
          function channel(v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }
          function contrast(element) {
            const target = drawn(element);
            if (!target.textContent.trim() || element.matches('input')) return null;
            const back = under(target);
            const ink = rgba(getComputedStyle(target).color);
            const fore = over([ink[0], ink[1], ink[2], ink[3] * Number(getComputedStyle(target).opacity)], back);
            const [high, low] = [luminance(fore), luminance(back)].sort((a, b) => b - a);
            return (high + 0.05) / (low + 0.05);
          }
          function look(key) {
            const element = keys.get(key);
            const target = drawn(element);
            const style = getComputedStyle(target);
            const accent = getComputedStyle(target, '::before');
            return {
              look: ['backgroundColor', 'backgroundImage', 'borderTopColor', 'color', 'boxShadow', 'filter'].map(name => style[name]).join(' | '),
              accent: accent.content !== 'none' && parseFloat(accent.width) >= 2 && parseFloat(accent.height) >= 12 ? accent.backgroundColor : '',
              contrast: contrast(element),
              transition: style.transitionDuration,
            };
          }
          let still = false;
          function quiet() {
            // The page's content policy refuses an added style element; each measured control's own style stops its motion.
            still = true;
            for (const type of ['click', 'input', 'change', 'pointerdown', 'mousedown', 'pointerup', 'mouseup', 'contextmenu']) {
              window.addEventListener(type, event => { if (!event.isTrusted) return; event.stopImmediatePropagation(); if (type === 'click') event.preventDefault(); }, true);
            }
          }
          function neutral() {
            for (let y = innerHeight - 2; y > 0; y -= 7) for (let x = innerWidth - 2; x > 0; x -= 7) {
              const hit = document.elementFromPoint(x, y);
              if (hit && !hit.closest(selector + ', label, .switch-wrap')) return { x, y };
            }
            throw new Error('No point over no control');
          }
          function settle() { document.body.offsetHeight; return true; }
          return { controls, look, quiet, neutral, settle };
        })();
        """;
}
