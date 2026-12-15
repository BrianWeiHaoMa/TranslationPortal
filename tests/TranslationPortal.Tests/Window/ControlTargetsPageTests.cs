using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Every control can be hit: on every view of the live and first-run setups, in both themes, at the largest window, at
/// the smallest, and at a 1280 x 800 window at 125% and 150% text size, each visible control is at least 24 px each
/// way to the pointer, a hit test at its centre returns it, and no two controls' pointer boxes overlap, so a click meant
/// for one never lands on its neighbour. At 150% Session's side cards, scrolled by the wheel and the keyboard, keep
/// those targets for every control they hold, and each answers a real click or key. A slider takes the pointer across
/// 24 px and still draws its 4 px track. Through the page's files in headless Edge, the composed app supplying the view.
/// </summary>
public sealed class ControlTargetsPageTests
{
    public static TheoryData<string, string, int, int> Windows()
    {
        var windows = new TheoryData<string, string, int, int>();
        foreach (var setup in ControlCensus.Setups)
        {
            foreach (var theme in new[] { "dark", "light" })
            {
                // 1024 x 640 and 853 x 533 are a 1280 x 800 window at 125% and 150% text size.
                foreach (var (width, height) in new[] { (1280, 800), (1024, 640), (853, 533), (800, 580) })
                {
                    windows.Add(setup, theme, width, height);
                }
            }
        }

        return windows;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void Every_visible_control_is_24_px_each_way_hits_itself_and_overlaps_no_other(string setup, string theme, int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, ControlCensus.Setup(setup, theme), ControlCensus.Inspection, page =>
        {
            var found = new List<string>();
            foreach (var view in ControlCensus.Views)
            {
                page.Evaluate<bool>(ControlCensus.Open(view));
                found.AddRange(CensusFaults(page, $"{setup} {theme} {width}x{height} {view[^1]}"));
                if (view[^1] == "nav-session")
                {
                    // The side cards below the column's fold, once it is scrolled to its end.
                    page.Evaluate<bool>("(document.querySelector('.side').scrollTop = 1e6, tpCensus.settle())");
                    found.AddRange(CensusFaults(page, $"{setup} {theme} {width}x{height} {view[^1]} scrolled"));
                    page.Evaluate<bool>("(document.querySelector('.side').scrollTop = 0, tpCensus.settle())");
                }
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>
    /// A 1280 x 800 window at 150% text size (and at 125%, and a shorter window 800 px wide or more), mid-call: an
    /// utterance that Cancel speech can end, long assigned keys and unset ones, memory of a few utterances with an
    /// eviction told. The wheel brings each side-card control wholly into view, where it is a 24 px target overlapping
    /// nothing and answers a real click; Incoming's call-app button keeps its box off its title and inside its status
    /// box, however short the app's name; Tab reaches the memory limit and Clear, which answer their keys; the column
    /// ends with every card shown, and the census of what is then in view holds.
    /// </summary>
    [Theory]
    [InlineData("dark", 853, 533)]
    [InlineData("light", 853, 533)]
    [InlineData("dark", 1024, 640)]
    [InlineData("dark", 853, 500)]
    public void At_150_percent_Session_side_controls_scroll_into_view_as_24_px_targets_and_answer_pointer_and_keys(string theme, int width, int height)
    {
        using var rig = new AppRig();
        var states = SessionFitStates.Fullest(rig);
        var hotkeys = JsonNode.Parse(states.Hotkeys())!;
        foreach (var row in hotkeys["rows"]!.AsArray())
        {
            row!["words"] = (string?)row["hotkey"] switch
            {
                "push-to-talk" => "Ctrl + Shift + Alt + Page Down",
                "incoming" => "Ctrl + Alt + Browser Favourites Button",
                "cancel" or "replay" => null,
                _ => row["words"]?.DeepClone(),
            };
        }

        PageStep[] steps = [.. rig.Sent.Select(Deliver), Deliver(hotkeys.ToJsonString()), states.Show(view =>
        {
            view["theme"]!["shown"] = theme;
            view["outgoing"]!["cancelCanAct"] = true;
            // A one-digit count leaves the eviction's button narrowest.
            view["recentConversation"]!["count"] = 3;
            view["recentConversation"]!["length"] = 8;
        })];

        var faults = OperateAtCssViewport(width, height, steps, ControlCensus.Inspection + Reach, page =>
        {
            var found = new List<string>();
            Assert.False(page.Evaluate<bool>("document.getElementById('cancel').disabled"));
            Assert.Equal("3 of", page.Evaluate<string>("document.getElementById('conversation-cap-info').textContent.trim()"));
            if (height == 533)
            {
                Assert.True(page.Evaluate<bool>("tpReach.scrolls()"), "At 150% the side cards should need the column to scroll.");
                Assert.True(page.Evaluate<bool>("tpReach.wraps()"), "The key chips should wrap onto a second row, where rows' pointer boxes could meet.");
                Assert.Equal(["Ctrl + Shift + F10 Off", "Cancel · set a key", "Ctrl + Alt + Browser Favourites Button Incoming"], page.Evaluate<string[]>("tpReach.chipWords()"));
            }

            void Reached(string selector)
            {
                RevealByWheel(page, selector);
                found.AddRange(TargetFaults(page, selector));
            }

            void Acted(string selector, string intent)
            {
                Reached(selector);
                var before = page.Evaluate<int>("tpReach.intents().length");
                PointerClick(page, selector);
                var after = page.Evaluate<string[]>("tpReach.intents()").Skip(before).ToArray();
                if (!after.Any(said => said.StartsWith(intent, StringComparison.Ordinal)))
                {
                    found.Add($"a click on {selector} posted [{string.Join(", ", after)}], not {intent}");
                }
            }

            void Opened(string selector, string openedExpression)
            {
                Reached(selector);
                PointerClick(page, selector);
                if (!page.Evaluate<bool>(openedExpression))
                {
                    found.Add($"a click on {selector} did not open what it opens");
                }

                page.Key("Escape", 27);
                page.Evaluate<bool>("tpReach.frames()");
            }

            Acted("#cancel", "cancel");
            Acted("#session-capture-open-mic", "set-outgoing-capture-style {\"value\":\"open-mic\"}");
            Opened("#incoming-summary-call-app", "document.getElementById('incoming-summary-call-app').getAttribute('aria-expanded') === 'true'");
            found.AddRange(page.Evaluate<string[]>("tpReach.callAppInBox()"));
            foreach (var chip in page.Evaluate<string[]>("tpReach.chips()"))
            {
                Reached(chip);
            }

            Opened("#conversation-context-open", "document.getElementById('conversation-context').getClientRects().length > 0");
            Opened("#conversation-cap-info", "document.getElementById('conversation-cap-info').getAttribute('aria-expanded') === 'true'");
            Reached("#session-conversation-length");
            Reached("#empty-conversation");
            Assert.True(page.Evaluate<bool>("tpReach.lastCardWhole()"), "The column's last card should scroll wholly into view.");
            found.AddRange(CensusFaults(page, $"{width}x{height} scrolled to the end"));

            found.AddRange(KeyboardFaults(page));
            found.AddRange(ChipFaults(page, rig, hotkeys));

            // An app named in one letter: the call-app button still takes 24 px each way.
            var shortName = states.View();
            shortName["theme"]!["shown"] = theme;
            shortName["incoming"]!["callApp"]!["name"] = "X";
            page.Deliver(shortName.ToJsonString());
            Reached("#incoming-summary-call-app");
            found.AddRange(page.Evaluate<string[]>("tpReach.callAppInBox()"));
            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>
    /// Ready and not in a call, at 150% text size: Session's entry line offers Assign for Incoming's missing key as a 24 px
    /// target that a real click follows to the Hotkeys & sounds row.
    /// </summary>
    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void At_150_percent_Assign_for_Incoming_is_a_24_px_target_that_a_click_follows(string theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var view = app.View.DeepClone().AsObject();
        view["theme"]!["shown"] = theme;
        PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())];

        var faults = OperateAtCssViewport(853, 533, steps, ControlCensus.Inspection + Reach, page =>
        {
            var found = TargetFaults(page, "#assign-incoming-from-session");
            found.AddRange(CensusFaults(page, "853x533 ready"));
            PointerClick(page, "#assign-incoming-from-session");
            if (!page.Evaluate<string[]>("tpReach.intents()").Contains("assign-hotkey {\"hotkey\":\"incoming\"}"))
            {
                found.Add("a click on Assign did not ask to assign Incoming's key");
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void A_slider_takes_the_pointer_across_24_px_and_draws_a_4_px_track_where_it_stood(int width, int height)
    {
        var sliders = OperateAtCssViewport(width, height, ControlCensus.Setup("live", "dark"), ControlCensus.Inspection, page => page.Evaluate<List<Slider>>("""
            [...document.querySelectorAll('input[type="range"]')].filter(slider => slider.getClientRects().length > 0).map(slider => {
              const box = slider.getBoundingClientRect();
              const style = getComputedStyle(slider);
              const row = slider.parentElement.getBoundingClientRect();
              // The track is drawn as the slider's background: full width, 4 px tall, centred in its box.
              return { id: slider.id, height: box.height, offset: box.top + box.height / 2 - (row.top + row.height / 2),
                track: style.backgroundSize.split(', ')[0], place: style.backgroundPositionY.split(', ')[0] };
            })
            """));

        Assert.Equal(4, sliders.Count);
        Assert.All(sliders, slider =>
        {
            Assert.True(slider.Height >= 23.5, $"{slider.Id} is {slider.Height} px tall");
            Assert.Equal("100% 4px", slider.Track);
            Assert.Equal("50%", slider.Place);
            Assert.True(Math.Abs(slider.Offset) < 1, $"{slider.Id} stands {slider.Offset} px off its row's centre");
        });
    }

    /// <summary>From the column's top, Tab reaches the memory limit and Clear, each scrolled wholly into view, and each answers its key.</summary>
    private static List<string> KeyboardFaults(PointerSession page)
    {
        var found = new List<string>();
        RevealByWheel(page, "#cancel");
        var top = page.Evaluate<double[]>("tpReach.headingPoint()");
        page.Move(top[0], top[1]);
        page.Press(top[0], top[1]);
        page.Release(top[0], top[1]);
        // The limit holds 8; the arrow up chooses another.
        foreach (var (selector, key, virtualKey, intent) in new[]
        {
            ("#session-conversation-length", "ArrowUp", 38, "set-recent-conversation-length"),
            ("#empty-conversation", "Enter", 13, "empty-conversation"),
        })
        {
            var presses = 0;
            while (!page.Evaluate<bool>($"document.activeElement === document.querySelector('{selector}')") && presses++ < 60)
            {
                page.Key("Tab", 9);
            }

            page.Evaluate<bool>("tpReach.settled()");
            found.AddRange(TargetFaults(page, selector));
            var before = page.Evaluate<int>("tpReach.intents().length");
            if (key == "Enter")
            {
                page.KeyWithText(key, virtualKey, "\r");
            }
            else
            {
                page.Key(key, virtualKey);
            }

            var after = page.Evaluate<string[]>("tpReach.intents()").Skip(before).ToArray();
            if (!after.Any(said => said.StartsWith(intent, StringComparison.Ordinal)))
            {
                found.Add($"{key} on {selector} posted [{string.Join(", ", after)}], not {intent}");
            }
        }

        return found;
    }

    /// <summary>Each key chip opens its Hotkeys & sounds row; the row's Stop ends the wait, and Session shows again between.</summary>
    private static List<string> ChipFaults(PointerSession page, AppRig rig, JsonNode hotkeys)
    {
        var found = new List<string>();
        foreach (var chip in page.Evaluate<string[]>("tpReach.chips()"))
        {
            RevealByWheel(page, chip);
            var before = page.Evaluate<int>("tpReach.intents().length");
            PointerClick(page, chip);
            var after = page.Evaluate<string[]>("tpReach.intents()").Skip(before).ToArray();
            var asked = after.FirstOrDefault(said => said.StartsWith("assign-hotkey", StringComparison.Ordinal));
            if (asked is null || page.Evaluate<bool>("document.getElementById('hotkeys-view').hidden"))
            {
                found.Add($"a click on {chip} posted [{string.Join(", ", after)}] and did not open Hotkeys & sounds");
            }
            else
            {
                // The host waits for a key; the row's Stop ends the wait, and the next chip can start one.
                var relayed = page.Relay(rig, page.Intents().Length - 1);
                PointerClick(page, $"#stop-assigning-{(string)JsonNode.Parse(asked["assign-hotkey ".Length..])!["hotkey"]!}-hotkey");
                page.Relay(rig, relayed);
                page.Deliver(hotkeys.ToJsonString());
            }

            PointerClick(page, "#nav-session");
        }

        return found;
    }

    /// <summary>The census of the controls now in view: size, hit test at the centre, and overlap.</summary>
    private static List<string> CensusFaults(PointerSession page, string where)
    {
        var found = new List<string>();
        var controls = page.Evaluate<List<Control>>("tpCensus.controls()");
        Assert.NotEmpty(controls);
        foreach (var control in controls)
        {
            if (control.Width < 23.5 || control.Height < 23.5)
            {
                found.Add($"{where}: {control.Key} is {control.Width:0.#} x {control.Height:0.#}");
            }

            if (control.Hit != control.Key)
            {
                found.Add($"{where}: a hit at {control.Key}'s centre returns {control.Hit}");
            }
        }

        for (var i = 0; i < controls.Count; i++)
        {
            for (var j = i + 1; j < controls.Count; j++)
            {
                var (a, b) = (controls[i], controls[j]);
                if (Overlap(a.Left, a.Top, a.Right, a.Bottom, b.Left, b.Top, b.Right, b.Bottom) is { } overlap)
                {
                    found.Add($"{where}: {a.Key} and {b.Key} overlap by {overlap}");
                }
            }
        }

        return found;
    }

    /// <summary>One control, which must lie wholly in view: its size, its hit test, and its overlap with any control in view.</summary>
    private static List<string> TargetFaults(PointerSession page, string selector)
    {
        var target = page.Evaluate<Reached>($"tpReach.target('{selector}')");
        var found = new List<string>();
        if (!target.Whole)
        {
            found.Add($"{selector} is not wholly in view ({target.Top:0.#}-{target.Bottom:0.#} in {target.ViewTop:0.#}-{target.ViewBottom:0.#})");
        }

        if (target.Width < 23.5 || target.Height < 23.5)
        {
            found.Add($"{selector} is {target.Width:0.#} x {target.Height:0.#}");
        }

        if (!target.HitsItself)
        {
            found.Add($"a hit at {selector}'s centre returns {target.Hit}");
        }

        foreach (var other in page.Evaluate<List<Control>>("tpCensus.controls()"))
        {
            var same = Math.Abs(other.Left - target.Left) < 0.01 && Math.Abs(other.Top - target.Top) < 0.01
                && Math.Abs(other.Right - target.Right) < 0.01 && Math.Abs(other.Bottom - target.Bottom) < 0.01;
            if (!same && Overlap(target.Left, target.Top, target.Right, target.Bottom, other.Left, other.Top, other.Right, other.Bottom) is { } overlap)
            {
                found.Add($"{selector} and {other.Key} overlap by {overlap}");
            }
        }

        return found;
    }

    private static string? Overlap(double aLeft, double aTop, double aRight, double aBottom, double bLeft, double bTop, double bRight, double bBottom)
    {
        var across = Math.Min(aRight, bRight) - Math.Max(aLeft, bLeft);
        var down = Math.Min(aBottom, bBottom) - Math.Max(aTop, bTop);
        return across > 0.5 && down > 0.5 ? $"{across:0.#} x {down:0.#}" : null;
    }

    /// <summary>Turns the wheel over Session's side column until <paramref name="selector"/> lies wholly in view.</summary>
    private static void RevealByWheel(PointerSession page, string selector)
    {
        for (var turn = 0; turn < 30; turn++)
        {
            var place = page.Evaluate<double[]>($"tpReach.place('{selector}')");
            if (place[0] == 0)
            {
                return;
            }

            page.Wheel(place[1], place[2], place[0] * 60);
            page.Evaluate<bool>("tpReach.settled()");
        }

        throw new InvalidOperationException($"The wheel did not bring {selector} into view.");
    }

    private static void PointerClick(PointerSession page, string selector)
    {
        var middle = page.Evaluate<double[]>($"tpReach.middle('{selector}')");
        page.Move(middle[0], middle[1]);
        page.Press(middle[0], middle[1]);
        page.Release(middle[0], middle[1]);
        page.Evaluate<bool>("tpReach.frames()");
    }

    /// <summary>
    /// Page script over Session's side column: <c>place(selector)</c> says which way the wheel must turn (0 when the
    /// control is wholly in view) and where over the column to turn it; <c>target(selector)</c> measures one control;
    /// <c>chips()</c> lists the key chips; <c>intents()</c> the intents posted, each as its name and its fields.
    /// </summary>
    private const string Reach = """
        window.tpReach = (() => {
          const side = () => document.querySelector('.side');
          const element = selector => document.querySelector(selector);
          function view(of) {
            let top = 0, bottom = innerHeight;
            for (let above = of.parentElement; above; above = above.parentElement) {
              const style = getComputedStyle(above);
              if (/(auto|scroll|hidden|clip)/.test(style.overflowY)) {
                const box = above.getBoundingClientRect();
                top = Math.max(top, box.top); bottom = Math.min(bottom, box.bottom);
              }
            }
            return { top, bottom };
          }
          function place(selector) {
            const box = element(selector).getBoundingClientRect();
            const seen = view(element(selector));
            const column = side().getBoundingClientRect();
            const way = box.top < seen.top - 0.5 ? -1 : box.bottom > seen.bottom + 0.5 ? 1 : 0;
            return [way, column.left + 4, (Math.max(column.top, 0) + Math.min(column.bottom, innerHeight)) / 2];
          }
          function target(selector) {
            const at = element(selector);
            const box = at.getBoundingClientRect();
            const seen = view(at);
            const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            const key = at.id ? '#' + at.id : selector;
            return { key, width: box.width, height: box.height, left: box.left, top: box.top, right: box.right, bottom: box.bottom,
              viewTop: seen.top, viewBottom: seen.bottom, whole: box.top >= seen.top - 0.5 && box.bottom <= seen.bottom + 0.5,
              hitsItself: !!hit && (hit === at || at.contains(hit)), hit: hit ? (hit.id ? '#' + hit.id : hit.tagName + '.' + hit.className) : 'nothing' };
          }
          function middle(selector) {
            const box = element(selector).getBoundingClientRect();
            return [box.left + box.width / 2, box.top + box.height / 2];
          }
          function chips() {
            return [...side().querySelectorAll('.keys-line :is(.key-unset, .key-assigned)')]
              .filter(chip => chip.getClientRects().length > 0)
              .map(chip => '#' + chip.closest('.keys-line').id + ' > :nth-child(' + ([...chip.parentElement.children].indexOf(chip) + 1) + ')');
          }
          function intents() {
            return window.standInPosted.map(message => JSON.parse(message)).filter(message => message.type === 'intent')
              .map(message => message.name + ' ' + JSON.stringify(message.arguments));
          }
          function frames() { return new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true)))); }
          function settled() {
            return new Promise(resolve => {
              let last = -1, still = 0, count = 0;
              (function tick() {
                const at = side().scrollTop;
                if (at === last) { if (++still >= 3) return resolve(true); } else { still = 0; last = at; }
                if (++count >= 120) return resolve(false);
                requestAnimationFrame(tick);
              })();
            });
          }
          const scrolls = () => side().scrollHeight > side().clientHeight + 1;
          function lastCardWhole() {
            const card = [...side().children].filter(child => child.getClientRects().length > 0).at(-1).getBoundingClientRect();
            const column = side().getBoundingClientRect();
            return card.top >= column.top - 0.5 && card.bottom <= column.bottom + 0.5;
          }
          function headingPoint() {
            const box = side().querySelector('.side-card h2').getBoundingClientRect();
            return [box.left + 4, box.top + box.height / 2];
          }
          const wraps = () => [...side().querySelectorAll('.keys-line')].some(line =>
            new Set([...line.querySelectorAll(':scope > :is(.key-unset, .key-assigned)')].filter(chip => chip.getClientRects().length > 0)
              .map(chip => Math.round(chip.getBoundingClientRect().top))).size > 1);
          const chipWords = () => [...side().querySelectorAll('.keys-line :is(.key-unset, .key-assigned)')]
            .filter(chip => chip.getClientRects().length > 0).map(chip => [...chip.childNodes].map(part => part.textContent.trim()).join(' '));
          function callAppInBox() {
            const button = element('#incoming-summary-call-app').getBoundingClientRect();
            const speak = element('#session-incoming-speak');
            const box = speak.getBoundingClientRect();
            const edge = parseFloat(getComputedStyle(speak).borderTopWidth);
            const title = speak.querySelector('.speak-heading').getBoundingClientRect();
            const faults = [];
            if (button.top < title.bottom - 0.5) faults.push(`the call-app button reaches ${(title.bottom - button.top).toFixed(1)} px up into Incoming's title`);
            if (button.bottom > box.bottom - edge + 0.5) faults.push(`the call-app button reaches ${(button.bottom - box.bottom + edge).toFixed(1)} px past its status box`);
            return faults;
          }
          return { place, target, middle, chips, chipWords, callAppInBox, intents, frames, settled, scrolls, wraps, lastCardWhole, headingPoint };
        })();
        """;

    private sealed record Reached(string Key, double Width, double Height, double Left, double Top, double Right, double Bottom,
        double ViewTop, double ViewBottom, bool Whole, bool HitsItself, string Hit);

    private sealed record Control(string Key, string Family, double Width, double Height, double Left, double Top, double Right, double Bottom, string Hit);

    private sealed record Slider(string Id, double Height, double Offset, string Track, string Place);
}
