using System.Text.Json;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The rail lists every view, Settings' five under a "Settings" label, each opened by one press of the real pointer, of
/// Enter or of Space: one item is current, the one whose view shows. Every item fits or scrolls into reach at the
/// standard and the largest text size, a shown label never lies over the header's controls, and each Settings view has
/// the height a second bar of tabs once took.
/// </summary>
public sealed class RailSettingsViewsPageTests
{
    private static readonly (string Id, string View, string Words)[] Items =
    [
        ("nav-session", "session-view", "Session"),
        ("nav-profiles", "profiles-view", "Profiles"),
        ("nav-engines", "engines-view", "Engines"),
        ("nav-audio-devices", "audio-devices-view", "Audio"),
        ("nav-outgoing", "outgoing-view", "Outgoing"),
        ("nav-incoming", "incoming-view", "Incoming"),
        ("nav-hotkeys", "hotkeys-view", "Hotkeys & sounds"),
        ("nav-voices", "voices-view", "Voices"),
        ("nav-general", "general-view", "General"),
    ];

    private static readonly string[] SettingsIds = ["nav-outgoing", "nav-incoming", "nav-hotkeys", "nav-voices", "nav-general"];

    private sealed record Shown(string[] Current, string[] Panels, string Focus);

    private const string ShownNow = """
        (() => ({
          current: [...document.querySelectorAll('[aria-current="page"]')].map((element) => element.id),
          panels: [...new Set([...document.querySelectorAll('[data-panel]')].filter((panel) => !panel.hidden).map((panel) => panel.dataset.panel))],
          focus: document.activeElement?.id ?? '',
        }))()
        """;

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Each_of_the_nine_views_opens_with_one_press_by_pointer_Enter_and_Space(int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, Loaded(translating: false), "", page =>
        {
            var faults = new List<string>();
            void Expect(string how, (string Id, string View, string Words) item)
            {
                var shown = page.Evaluate<Shown>(ShownNow);
                if (shown.Current.Length != 1 || shown.Current[0] != item.Id)
                    faults.Add($"{how} {item.Id}: current is [{string.Join(", ", shown.Current)}]");
                if (shown.Panels.Length != 1 || shown.Panels[0] != item.View)
                    faults.Add($"{how} {item.Id}: shown panels are [{string.Join(", ", shown.Panels)}]");
                if (shown.Focus != item.Id)
                    faults.Add($"{how} {item.Id}: focus is on '{shown.Focus}'");
            }

            // Each press leaves the view the one before it opened, so every press changes the view.
            var order = Items.Skip(1).Append(Items[0]).ToArray();
            foreach (var item in order)
            {
                page.ClickId(item.Id);
                Expect("Pointer", item);
            }

            foreach (var (how, press) in new (string, Action)[]
            {
                ("Enter", () => page.KeyWithText("Enter", 13, "\r")),
                ("Space", () => page.Key(" ", 32)),
            })
            {
                // General is open, and Tab takes the keyboard down the rail from its top.
                page.ClickId("nav-general");
                foreach (var item in Items)
                {
                    if (item == Items[0])
                    {
                        StartKeysAtTheRailsTop(page);
                    }

                    page.Key("Tab", 9);
                    press();
                    Expect(how, item);
                }
            }

            faults.AddRange(page.Evaluate<string[]>(GroupToldApart + "(" + (width < 1080 ? "true" : "false") + ")"));
            return faults;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    // The five Settings views stand apart from the four above them: a "Settings" label with words at full width, a rule
    // as icons, and a group a screen reader names "Settings".
    private const string GroupToldApart = """
        ((compact) => {
          const faults = [];
          const group = document.querySelector('.rail [role="group"]');
          const label = group && document.getElementById(group.getAttribute('aria-labelledby'));
          if (!group || label?.textContent.trim() !== 'Settings') return ['No rail group labelled Settings'];
          const ids = [...group.querySelectorAll('.nav-item')].map((button) => button.id).join(',');
          if (ids !== 'nav-outgoing,nav-incoming,nav-hotkeys,nav-voices,nav-general') faults.push('The Settings group holds ' + ids);
          const audio = document.getElementById('nav-audio-devices').getBoundingClientRect();
          const first = document.getElementById('nav-outgoing').getBoundingClientRect();
          const mark = label.getBoundingClientRect();
          if (mark.height < 1 || mark.width < 16) faults.push('The group\'s label is not drawn: ' + mark.width + ' x ' + mark.height);
          if (mark.top < audio.bottom - 0.5 || mark.bottom > first.top + 0.5) faults.push('The group\'s label is not between Audio and Outgoing');
          const style = getComputedStyle(label);
          if (compact) {
            const ruled = parseFloat(style.borderTopWidth) > 0 && style.borderTopColor !== 'rgba(0, 0, 0, 0)';
            if (!ruled) faults.push('As icons, no rule sets the Settings group apart');
          } else if (style.opacity === '0' || !window.standInTextVisible?.(label) && label.innerText.trim() !== 'Settings') {
            faults.push('At full width the Settings label is not shown');
          }
          return faults;
        })
        """;

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(1080, 580)]
    [InlineData(800, 580)]
    // The same windows at the largest text size, which zooms the page by 150 %.
    [InlineData(853, 533)]
    [InlineData(720, 387)]
    [InlineData(533, 387)]
    public void Every_item_and_the_foot_fits_or_scrolls_into_reach(int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, Loaded(translating: false), "", page =>
        {
            page.ReduceMotion();
            var faults = new List<string>(page.Evaluate<string[]>(ItemSizes));
            var rail = page.Evaluate<double[]>("(() => { const box = document.querySelector('.rail').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");

            // The wheel brings the last item and the foot into the window, and back.
            page.Wheel(rail[0], rail[1], 3000);
            page.Evaluate<bool>(Settled);
            faults.AddRange(page.Evaluate<string[]>(Whole + "(['nav-general', 'virtual-microphone-rail'], 'after the wheel')"));
            page.Wheel(rail[0], rail[1], -3000);
            page.Evaluate<bool>(Settled);
            faults.AddRange(page.Evaluate<string[]>(Whole + "(['nav-session'], 'after the wheel back')"));

            // Tab reaches each in turn and brings it whole into the window.
            StartKeysAtTheRailsTop(page);
            foreach (var id in Items.Select(item => item.Id).Append("virtual-microphone-rail"))
            {
                page.Key("Tab", 9);
                page.Evaluate<bool>(Settled);
                var focus = page.Evaluate<string>("document.activeElement?.id ?? ''");
                if (focus != id)
                {
                    faults.Add($"Tab reached '{focus}' where {id} was next");
                    break;
                }

                faults.AddRange(page.Evaluate<string[]>(Whole + "(['" + id + "'], 'under the keyboard')"));
            }

            // Each item changes under the real pointer's hover, and again while pressed.
            foreach (var item in Items.Skip(1))
            {
                var middle = page.Evaluate<double[]>(
                    "(() => { const element = document.getElementById('" + item.Id + "'); element.scrollIntoView({ block: 'nearest' });"
                    + " const box = element.getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
                page.Move(width - 4, height - 4);
                var rest = page.Evaluate<string>(Fill(item.Id));
                page.Move(middle[0], middle[1]);
                var hover = page.Evaluate<string>(Fill(item.Id));
                page.Press(middle[0], middle[1]);
                var pressed = page.Evaluate<string>(Fill(item.Id));
                page.Release(middle[0], middle[1]);
                if (hover == rest) faults.Add($"{item.Id} does not change under the pointer: {rest}");
                if (pressed == hover) faults.Add($"{item.Id} does not change while pressed: {hover}");
            }

            return faults;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    // A press on the rail's own padding, above its first item: the next Tab goes to Session's item.
    private static void StartKeysAtTheRailsTop(PointerSession page)
    {
        var corner = page.Evaluate<double[]>("(() => { const box = document.querySelector('.rail').getBoundingClientRect(); return [box.left + 3, box.top + 3]; })()");
        page.Move(corner[0], corner[1]);
        page.Press(corner[0], corner[1]);
        page.Release(corner[0], corner[1]);
    }

    private static string Fill(string id) =>
        "(() => { const style = getComputedStyle(document.getElementById('" + id + "')); return [style.backgroundColor, style.backgroundImage, style.color, style.boxShadow].join('|'); })()";

    private const string Settled = "new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(() => done(true), 50))))";

    // Every rail item and the foot at least 24 px each way, and "Hotkeys & sounds" whole wherever labels show.
    private const string ItemSizes = """
        (() => {
          const faults = [];
          for (const button of document.querySelectorAll('.rail .nav-item, .rail .rail-foot')) {
            const box = button.getBoundingClientRect();
            if (box.width < 24 || box.height < 24) faults.push(button.id + ' is ' + box.width + ' x ' + box.height);
          }
          const label = document.querySelector('#nav-hotkeys > span:last-child');
          if (getComputedStyle(label).position !== 'fixed') {
            const words = document.createRange();
            words.selectNodeContents(label);
            const text = words.getBoundingClientRect();
            const box = document.getElementById('nav-hotkeys').getBoundingClientRect();
            if (label.scrollWidth > label.clientWidth + 0.5 || text.right > box.right + 0.5 || words.getClientRects().length !== 1)
              faults.push('Hotkeys & sounds is not whole on one line: ' + label.innerText);
          }
          return faults;
        })()
        """;

    // Each of `ids` whole inside the window and inside the rail's own box.
    private const string Whole = """
        ((ids, when) => {
          const faults = [];
          const rail = document.querySelector('.rail').getBoundingClientRect();
          for (const id of ids) {
            const box = document.getElementById(id).getBoundingClientRect();
            const inside = box.top >= Math.max(0, rail.top) - 0.5 && box.bottom <= Math.min(innerHeight, rail.bottom) + 0.5
              && box.left >= -0.5 && box.right <= innerWidth + 0.5;
            if (!inside) faults.push(id + ' is not whole in the window ' + when + ': ' + Math.round(box.top) + '..' + Math.round(box.bottom)
              + ' in ' + Math.round(rail.top) + '..' + Math.round(Math.min(innerHeight, rail.bottom)));
          }
          return faults;
        })
        """;

    [Theory]
    [InlineData(800, 580)]
    // The largest text size in a short window: the rail scrolls, beside the header and below it.
    [InlineData(720, 387)]
    [InlineData(533, 387)]
    public void A_pressed_items_label_leaves_the_header_and_Off_takes_the_press(int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, Loaded(translating: true), "", page =>
        {
            page.ReduceMotion();
            var faults = new List<string>();
            var off = page.Evaluate<double[]>("(() => { const box = document.getElementById('outgoing-off').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            var main = page.Evaluate<double[]>("(() => { const box = document.querySelector('main.view').getBoundingClientRect(); return [box.left + box.width / 2, box.bottom - 20]; })()");
            var rail = page.Evaluate<double[]>("(() => { const box = document.querySelector('.rail').getBoundingClientRect(); return [box.left + 4, box.top + box.height / 2]; })()");
            foreach (var item in Items.Skip(1).Append(Items[0]))
            {
                var middle = page.Evaluate<double[]>(
                    "(() => { const element = document.getElementById('" + item.Id + "'); element.scrollIntoView({ block: 'nearest' });"
                    + " const box = element.getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
                page.Evaluate<bool>(Settled);
                page.Move(middle[0], middle[1]);
                faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('" + item.Id + "', 'with the pointer resting on " + item.Id + "')"));
                faults.AddRange(page.Evaluate<string[]>(LabelWords + "('" + item.Id + "', " + JsonSerializer.Serialize(item.Words) + ")"));
                page.Press(middle[0], middle[1]);
                page.Release(middle[0], middle[1]);
                page.Move(off[0], off[1]);
                faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "(null, 'with the pointer on Off after pressing " + item.Id + "')"));
                var before = page.Intents().Length;
                page.Press(off[0], off[1]);
                page.Release(off[0], off[1]);
                var posted = page.Intents().Skip(before).ToArray();
                if (posted.Length != 1 || !posted[0].Contains("\"outgoing-mode\"", StringComparison.Ordinal) || !posted[0].Contains("\"off\"", StringComparison.Ordinal))
                    faults.Add($"After {item.Id}, Off's press posted [{string.Join(", ", posted)}]");
            }

            // With the keyboard's focus on each item in turn, and the pointer away from the rail.
            StartKeysAtTheRailsTop(page);
            page.Move(main[0], main[1]);
            foreach (var item in Items)
            {
                page.Key("Tab", 9);
                page.Evaluate<bool>(Settled);
                faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('" + item.Id + "', 'with the keyboard on " + item.Id + "')"));
            }

            // The rail wheeled under a focused item's open label: the label follows its item, or goes with it.
            StartKeysAtTheRailsTop(page);
            page.Key("Tab", 9);
            page.Key("Tab", 9);
            page.Move(main[0], main[1]);
            foreach (var turn in new[] { 150, 150, -300 })
            {
                page.Wheel(rail[0], rail[1], turn);
                page.Evaluate<bool>(Settled);
                faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "(null, 'after the rail was wheeled by " + turn + " under the Profiles label')"));
            }

            return faults;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(720, 387)]
    [InlineData(533, 387)]
    public void A_bottom_rail_label_stays_inside_the_window_and_below_the_header(int width, int height)
    {
        var (idleSteps, idleView, translatingView, missingView) = RailFootStates();
        var faults = OperateAtCssViewport(width, height, idleSteps, "", page =>
        {
            page.ReduceMotion();
            var faults = new List<string>();
            var main = page.Evaluate<double[]>("(() => { const box = document.querySelector('main.view').getBoundingClientRect(); return [box.left + box.width / 2, box.bottom - 20]; })()");
            var rail = page.Evaluate<double[]>("(() => { const box = document.querySelector('.rail').getBoundingClientRect(); return [box.left + 4, box.top + box.height / 2]; })()");

            // Real Tab down the rail to the virtual-microphone foot, then grow its label while it stays focused.
            StartKeysAtTheRailsTop(page);
            page.Move(main[0], main[1]);
            for (var step = 0; step < Items.Length + 1; step++)
            {
                page.Key("Tab", 9);
            }

            page.Evaluate<bool>(Settled);
            faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('virtual-microphone-rail', 'with Tab on the installed rail foot')"));

            page.Deliver(translatingView);
            page.Evaluate<bool>(Settled);
            if (page.Evaluate<bool>("document.getElementById('rail-microphone-use').hidden"))
                faults.Add("The rail foot did not show its unused line while translating");
            faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('virtual-microphone-rail', 'once the rail foot adds its unused line')"));

            page.Deliver(missingView);
            page.Evaluate<bool>(Settled);
            faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('virtual-microphone-rail', 'once the rail foot switches to Missing')"));

            // Clear rail focus with a real click on main so pointer hover alone opens the label.
            page.Move(main[0], main[1]);
            page.Press(main[0], main[1]);
            page.Release(main[0], main[1]);
            page.Evaluate<bool>(Settled);
            if (page.Evaluate<bool>("document.querySelector('.rail button[data-label-open]') !== null"))
                faults.Add("A rail label stayed open after focus left the rail");

            var footPoint = page.Evaluate<double[]>("(() => { const box = document.getElementById('virtual-microphone-rail').getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
            page.Move(footPoint[0], footPoint[1]);
            page.Evaluate<bool>(Settled);
            faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('virtual-microphone-rail', 'with the pointer resting on the rail foot')"));

            if (height < 580)
            {
                page.Move(main[0], main[1]);
                page.Deliver(idleView);
                page.Wheel(rail[0], rail[1], -3000);
                page.Evaluate<bool>(Settled);

                string[] targets = width < 600 ? ["nav-general", "virtual-microphone-rail"] : ["virtual-microphone-rail"];
                var seen = new HashSet<string>();
                for (var step = 0; step < 35 && seen.Count < targets.Length; step++)
                {
                    page.Wheel(rail[0], rail[1], 12);
                    page.Evaluate<bool>(Settled);
                    foreach (var id in targets)
                    {
                        if (seen.Contains(id)) continue;
                        var hover = page.Evaluate<double[]?>(
                            "(() => { const b = document.getElementById('" + id + "').getBoundingClientRect();"
                            + " const r = document.querySelector('.rail').getBoundingClientRect();"
                            + " const c = b.top + b.height / 2;"
                            + " return c >= r.top && c <= r.bottom && b.bottom > r.bottom + 2 ? [b.left + b.width / 2, b.top + 4] : null; })()");
                        if (hover is null) continue;
                        seen.Add(id);
                        page.Move(hover[0], hover[1]);
                        page.Evaluate<bool>(Settled);
                        faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('" + id + "', 'while hovering bottom-scrolled " + id + "')"));
                        if (id == "virtual-microphone-rail")
                        {
                            // Grow the hovered foot label while the pointer stays still at the rail's bottom edge.
                            page.Deliver(translatingView);
                            page.Evaluate<bool>(Settled);
                            faults.AddRange(page.Evaluate<string[]>(LabelsAgainstHeader + "('" + id + "', 'once hovered bottom-scrolled foot adds its unused line')"));
                        }

                        page.Move(main[0], main[1]);
                    }
                }

                foreach (var id in targets)
                {
                    if (!seen.Contains(id)) faults.Add($"Wheel never placed {id} straddling the rail bottom at {width}x{height}");
                }
            }

            return faults;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    private static (PageStep[] IdleSteps, string IdleView, string TranslatingView, string MissingView) RailFootStates()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.CableRecording!.Sessions = [];
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "We are playing.").IsSaved);
        app.PageLoaded();
        app.Advance(TimeSpan.FromSeconds(1));
        app.Settle();
        var idleSteps = app.Sent.Select(Deliver).ToArray();
        var idleView = app.View.ToJsonString();

        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();
        var translatingView = app.View.ToJsonString();

        app.Edge.CableRecording.Remove();
        app.Cable!.Remove();
        app.Settle();
        var missingView = app.View.ToJsonString();
        return (idleSteps, idleView, translatingView, missingView);
    }

    [Fact]
    public void An_open_label_moves_below_a_header_that_grows_under_it()
    {
        var faults = OperateAtCssViewport(800, 580, Loaded(translating: true), "", page =>
        {
            StartKeysAtTheRailsTop(page);
            page.Key("Tab", 9);
            page.Key("Tab", 9);
            page.Key(" ", 32);
            page.Evaluate<bool>(Settled);
            var before = page.Evaluate<double>("document.querySelector('header.status').getBoundingClientRect().height");
            // Narrower, the header takes more rows while Profiles' label stays open under the keyboard.
            page.ResizeViewport(760, 580);
            page.Evaluate<bool>(Settled);
            var after = page.Evaluate<double>("document.querySelector('header.status').getBoundingClientRect().height");
            var faults = new List<string>(page.Evaluate<string[]>(LabelsAgainstHeader + "('nav-profiles', 'once the header grew')"));
            if (after <= before) faults.Add($"The header did not grow: {before} then {after}");
            return faults;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    // Every rail label drawn now: none meets a header control's box or the header's bottom, and the one of `owner` is drawn whole in the window.
    private const string LabelsAgainstHeader = """
        ((owner, when) => {
          const faults = [];
          const headerBottom = document.querySelector('header.status').getBoundingClientRect().bottom;
          const controls = [...document.querySelectorAll('header.status button')].filter((button) => button.getClientRects().length > 0);
          const drawn = [...document.querySelectorAll('.rail button > span:last-child')]
            .filter((label) => Number(getComputedStyle(label).opacity) > 0 && label.getClientRects().length > 0);
          if (owner && !drawn.some((label) => label.parentElement.id === owner)) faults.push(owner + '\'s label is not drawn ' + when);
          for (const label of drawn) {
            const box = label.getBoundingClientRect();
            if (box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5 || box.top < -0.5)
              faults.push(label.parentElement.id + '\'s label leaves the window (' + Math.round(box.top) + '..' + Math.round(box.bottom) + ' in 0..' + innerHeight + ') ' + when);
            if (box.top < headerBottom - 0.5)
              faults.push(label.parentElement.id + '\'s label meets the header (' + Math.round(box.top) + ' < ' + Math.round(headerBottom) + ') ' + when);
            for (const control of controls) {
              const other = control.getBoundingClientRect();
              const meets = box.left < other.right && box.right > other.left && box.top < other.bottom && box.bottom > other.top;
              if (meets) faults.push(label.parentElement.id + '\'s label lies over ' + (control.id || control.className) + ' ' + when);
            }
          }
          return faults;
        })
        """;

    // As icons, a Settings item's shown label names it as the sentences do: "Settings → Incoming", never the header's word alone.
    private const string LabelWords = """
        ((id, words) => {
          const label = document.querySelector('#' + id + ' > span:last-child');
          const prefix = getComputedStyle(label, '::before').content;
          const settings = ['nav-outgoing', 'nav-incoming', 'nav-hotkeys', 'nav-voices', 'nav-general'].includes(id);
          const said = (prefix.startsWith('"') ? JSON.parse(prefix.split(' / ')[0]) : '') + label.textContent;
          const expected = (settings ? 'Settings → ' : '') + words;
          return said === expected ? [] : [id + '\'s label reads "' + said + '", expected "' + expected + '"'];
        })
        """;

    [Theory]
    [InlineData(1280, 800, "idle")]
    [InlineData(1280, 800, "docked")]
    [InlineData(1280, 800, "dialog")]
    [InlineData(800, 580, "idle")]
    [InlineData(800, 580, "docked")]
    [InlineData(800, 580, "dialog")]
    public void Settings_views_begin_where_the_bar_began_and_reach_their_last_control(int width, int height, string state)
    {
        var steps = Loaded(translating: state != "idle").ToList();
        if (state != "idle")
        {
            steps.Add(Deliver(WindowMessages.Entry(new TranscriptEntry(1, 1, Direction.Outgoing, "右に敵", "Enemy on the right", UtteranceOutcome.Voiced, null), false)));
        }

        var faults = OperateAtCssViewport(width, height, [.. steps], "", page =>
        {
            var faults = new List<string>();
            page.ClickId("nav-profiles");
            var top = page.Evaluate<double>("document.querySelector('[data-panel=\"profiles-view\"]').getBoundingClientRect().top");
            foreach (var id in SettingsIds)
            {
                page.ClickId(id);
                if (state == "dialog")
                {
                    page.ClickId("profile-chip");
                    page.ClickId("profile-menu-edit");
                }

                faults.AddRange(page.Evaluate<string[]>(BeginsAndReaches + "('" + id + "', " + top.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", " + (state == "docked" ? "true" : "false") + ")"));
                if (state == "dialog")
                {
                    page.Key("Escape", 27);
                }
            }

            return faults;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    private const string BeginsAndReaches = """
        ((id, top, docked) => {
          const faults = [];
          const view = document.getElementById(id).getAttribute('aria-controls');
          const panel = document.querySelector('[data-panel="' + view + '"]');
          const begins = panel.getBoundingClientRect().top;
          if (Math.abs(begins - top) > 0.5) faults.push(view + ' begins at ' + begins + ', Profiles at ' + top);
          if (docked && document.getElementById('live-transcript-dock').hidden) faults.push(view + ' has no docked transcript');
          const scroller = panel.querySelector(':scope > .page') ?? panel;
          scroller.scrollTop = scroller.scrollHeight;
          const controls = [...panel.querySelectorAll('button, input, select, textarea, [tabindex="0"]')]
            .filter((control) => control.getClientRects().length > 0 && !control.closest('[role="dialog"], dialog, .scrim'));
          const last = controls.at(-1);
          const room = scroller.getBoundingClientRect();
          const box = last?.getBoundingClientRect();
          if (!last || box.top < room.top - 0.5 || box.bottom > Math.min(room.bottom, innerHeight) + 0.5)
            faults.push(view + '\'s last control ' + (last?.id || last?.className) + ' is not reached: ' + (box && Math.round(box.top) + '..' + Math.round(box.bottom)) + ' in ' + Math.round(room.top) + '..' + Math.round(room.bottom));
          scroller.scrollTop = 0;
          return faults;
        })
        """;

    private static PageStep[] Loaded(bool translating)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "We are playing.").IsSaved);
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }
}
