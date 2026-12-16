using System.Text.Json;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Depth and contrast in both themes (G32): dark surfaces step lighter from the rail to the page, the status header,
/// cards, controls and raised menus; solid buttons carry high-contrast inks and Session's Outgoing voice slider takes
/// Outgoing's teal; a keyboard focus ring inside an open menu stays visible, inside the menu, under the pointer too;
/// switch knobs and slider travel stand 3:1 off what they sit on; and secondary words (placeholders, Cloud badges,
/// remedy links, menu and choice labels, the call-app trigger, the rail's setup count, active docked rows) stay 4.5:1
/// at rest, under a real hovering pointer and a real held press. Through the page's files in headless Edge, the composed
/// app supplying the view, at the ordinary window, the smallest one and 150 % text size.
/// </summary>
public sealed class ContrastAndDepthPageTests
{
    public static TheoryData<string, int, int> Sizes() => new()
    {
        { "dark", 1280, 800 }, { "dark", 800, 580 }, { "dark", 853, 533 },
        { "light", 1280, 800 }, { "light", 800, 580 }, { "light", 853, 533 },
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Surfaces_step_in_depth_and_solid_fills_and_the_outgoing_slider_carry_their_inks(string theme, int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, Live(theme), Script, page =>
        {
            Assert.True(Open(page, "#engine-chip", "#engine-menu") > 0, "The engine menu did not open");
            return page.Evaluate<List<string>>("tpContrast.depth()");
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void A_keyboard_focus_ring_inside_an_open_menu_stays_visible_and_whole_under_the_pointer(string theme, int width, int height)
    {
        (string[] View, string Trigger)[] menus =
        [
            (["nav-session"], "#engine-chip"), (["nav-session"], "#profile-chip"), (["nav-session"], "#incoming-summary-call-app"),
            (["nav-session"], "#transcript .entry .entry-copy"), (["nav-profiles"], ".profile-list .profile-more"),
        ];
        var faults = OperateAtCssViewport(width, height, Live(theme), Script, page =>
        {
            var found = new List<string>();
            foreach (var (view, trigger) in menus)
            {
                page.Evaluate<bool>(ControlCensus.Open(view));
                Assert.True(page.Evaluate<bool>($"tpContrast.focus({Js(trigger)})"), $"No {trigger} shown");
                page.KeyWithText("Enter", 13, "\r");
                page.Key("ArrowDown", 40);
                var where = $"{theme} {width}x{height} {trigger}";
                var rest = page.Evaluate<Ring>("tpContrast.ring()");
                if (rest.Fault is { } fault)
                {
                    found.Add($"{where}: {fault}");
                    page.Key("Escape", 27);
                    continue;
                }

                page.Move(rest.X, rest.Y);
                var hovered = page.Evaluate<Ring>("tpContrast.ring()");
                page.Press(rest.X, rest.Y);
                var pressed = page.Evaluate<Ring>("tpContrast.ring()");
                var away = page.Evaluate<Spot>("tpCensus.neutral()");
                page.Move(away.X, away.Y);
                page.Release(away.X, away.Y);
                page.Key("Escape", 27);

                if (rest.Style != "solid" || rest.Width != 2 || rest.Offset + rest.Width > 0 || !rest.Teal)
                {
                    found.Add($"{where} {rest.Key}: ring {rest.Style} {rest.Width}px offset {rest.Offset}px teal {rest.Teal}");
                }

                if (!rest.Inside)
                {
                    found.Add($"{where} {rest.Key}: the ring leaves the menu box");
                }

                foreach (var (state, ring, least) in new[] { ("at rest", rest, 4.5), ("hovered", hovered, 3.0), ("pressed", pressed, 3.0) })
                {
                    if (ring.Fault is { } lost)
                    {
                        found.Add($"{where} {state}: {lost}");
                    }
                    else if (!(ring.Contrast >= least))
                    {
                        found.Add($"{where} {rest.Key}: ring {ring.Contrast:0.00}:1 {state}");
                    }
                }
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Every_switch_knob_stands_off_its_track_off_and_on(string theme, int width, int height)
    {
        var (faults, measured) = OperateAtCssViewport(width, height, Ready(theme), Script, page =>
        {
            var found = new List<string>();
            var seen = new HashSet<string>();
            foreach (var view in ControlCensus.Views)
            {
                page.Evaluate<bool>(ControlCensus.Open(view));
                foreach (var knob in page.Evaluate<List<Knob>>("tpContrast.knobs()"))
                {
                    if (!seen.Add(knob.Key))
                    {
                        continue;
                    }

                    var spot = page.Evaluate<List<Knob>>($"tpContrast.reveal({Js(knob.Key)}) && tpContrast.knobs()").Single(again => again.Key == knob.Key);
                    page.Move(spot.X, spot.Y);
                    var hovered = page.Evaluate<List<Knob>>("tpContrast.knobs()").Single(again => again.Key == knob.Key);
                    var away = page.Evaluate<Spot>("tpCensus.neutral()");
                    page.Move(away.X, away.Y);
                    foreach (var (state, ratio) in new[] { ("off", knob.Off), ("on", knob.On), ("hovered", hovered.Shown) })
                    {
                        if (!(ratio >= 3))
                        {
                            found.Add($"{theme} {width}x{height} {knob.Key}: knob {ratio:0.00}:1 {state}");
                        }
                    }
                }
            }

            // The Profile menu offers the same switch in a row: its edge stays 3:1 on the row hovered and pressed.
            page.Evaluate<bool>(ControlCensus.Open(["nav-session"]));
            Assert.True(Open(page, "#profile-chip", "#profile-menu") > 0, "The Profile menu did not open");
            var row = page.Evaluate<Spot>("tpContrast.spot('#profile-menu-separate')");
            var edges = new List<(string, double)> { ("at rest", page.Evaluate<double>("tpContrast.switchEdge('#profile-menu-separate')")) };
            page.Move(row.X, row.Y);
            edges.Add(("hovered", page.Evaluate<double>("tpContrast.switchEdge('#profile-menu-separate')")));
            page.Press(row.X, row.Y);
            edges.Add(("pressed", page.Evaluate<double>("tpContrast.switchEdge('#profile-menu-separate')")));
            var outside = page.Evaluate<Spot>("tpCensus.neutral()");
            page.Move(outside.X, outside.Y);
            page.Release(outside.X, outside.Y);
            found.AddRange(edges.Where(edge => !(edge.Item2 >= 3)).Select(edge => $"{theme} {width}x{height} #profile-menu-separate: switch edge {edge.Item2:0.00}:1 {edge.Item1}"));
            return (found, seen);
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.Superset(new HashSet<string> { "#headphone-test-switch", "#separate-incoming-toggle", "#listening" }, measured);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Every_slider_shows_its_travel_and_its_fill_against_its_card(string theme, int width, int height)
    {
        var (faults, measured) = OperateAtCssViewport(width, height, Ready(theme), Script, page =>
        {
            var found = new List<string>();
            var seen = new HashSet<string>();
            page.Evaluate<object>("tpCensus.quiet()");
            foreach (var view in ControlCensus.Views)
            {
                page.Evaluate<bool>(ControlCensus.Open(view));
                foreach (var shown in page.Evaluate<List<Slider>>("tpContrast.sliders()"))
                {
                    if (!seen.Add(shown.Key))
                    {
                        continue;
                    }

                    var slider = page.Evaluate<List<Slider>>($"tpContrast.reveal({Js(shown.Key)}) && tpContrast.sliders()").Single(again => again.Key == shown.Key);
                    page.Move(slider.X, slider.Y);
                    var hovered = page.Evaluate<List<Slider>>("tpContrast.sliders()").Single(again => again.Key == slider.Key);
                    page.Press(slider.X, slider.Y);
                    var pressed = page.Evaluate<List<Slider>>("tpContrast.sliders()").Single(again => again.Key == slider.Key);
                    page.Release(slider.X, slider.Y);
                    var away = page.Evaluate<Spot>("tpCensus.neutral()");
                    page.Move(away.X, away.Y);
                    var where = $"{theme} {width}x{height} {slider.Key}";
                    foreach (var (state, read) in new[] { ("at rest", slider), ("hovered", hovered), ("pressed", pressed) })
                    {
                        if (!(read.Track >= 3))
                        {
                            found.Add($"{where}: unfilled track {read.Track:0.00}:1 {state}");
                        }

                        if (!(read.Fill >= 3))
                        {
                            found.Add($"{where}: fill {read.Fill:0.00}:1 {state}");
                        }
                    }

                    if (!(hovered.TrackLuminanceStep > 0 && pressed.TrackLuminanceStep > hovered.TrackLuminanceStep))
                    {
                        found.Add($"{where}: the track does not strengthen hovered then pressed");
                    }

                    if (slider.Height < 24 || !slider.Size.EndsWith(" 4px", StringComparison.Ordinal))
                    {
                        found.Add($"{where}: pointer box {slider.Height}px, drawn track {slider.Size}");
                    }
                }
            }

            // Session's own-voice slider turns amber while the user's microphone is audible in the call.
            found.AddRange(page.Evaluate<List<string>>("tpContrast.audibleOwnVoice()").Select(fault => $"{theme} {width}x{height} {fault}"));
            return (found, seen);
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.Superset(new HashSet<string> { "#session-outgoing-voice-volume", "#session-original-volume", "#session-incoming-voice-volume" }, measured);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Secondary_words_stay_readable_at_rest_hovered_and_pressed_on_call_and_settings_surfaces(string theme, int width, int height)
    {
        var faults = OperateAtCssViewport(width, height, Live(theme, inProgress: true), Script, page =>
        {
            var found = new List<string>();
            var where = $"{theme} {width}x{height}";
            found.AddRange(page.Evaluate<List<string>>("tpContrast.placeholders()").Select(fault => $"{where} {fault}"));

            page.Evaluate<bool>(ControlCensus.Open(["nav-session"]));
            found.AddRange(Operated(page, where, "#incoming-summary-call-app", "#incoming-summary-call-app-name"));
            found.AddRange(Operated(page, where, "#engine-chip", "#engine-chip .tag:not(:empty)", optional: true));

            // Every item of the open engine menu and the profile menu: Cloud badges and their trailing metadata.
            foreach (var (chip, menu) in new[] { ("#engine-chip", "#engine-menu"), ("#profile-chip", "#profile-menu") })
            {
                var items = Open(page, chip, menu);
                Assert.True(items > 0, $"No items in {menu}");
                for (var at = 0; at < items; at++)
                {
                    Open(page, chip, menu);
                    page.Evaluate<bool>($"tpContrast.mark({Js(menu)}, {at})");
                    found.AddRange(Operated(page, where, "[data-measured]", "[data-measured] :is(.tag:not(:empty), .end, .menu-detail, .menu-cause)", optional: true));
                }

                page.Key("Escape", 27);
            }

            page.Evaluate<bool>(ControlCensus.Open(["nav-engines"]));
            found.AddRange(Operated(page, where, "#engines-view .engine-row:has(:is(.tag-cloud, .tag.is-cloud))", "#engines-view .engine-row :is(.tag-cloud, .tag.is-cloud)"));

            page.Evaluate<bool>(ControlCensus.Open(["nav-outgoing"]));
            found.AddRange(Operated(page, where, "#outgoing-view .choice.is-selected", "#outgoing-view .choice.is-selected .choice-text"));

            // Active docked rows, beside a Settings view, with the pointer over them.
            page.Evaluate<bool>(ControlCensus.Open(["nav-profiles"]));
            found.AddRange(Operated(page, where, ".live-transcript-dock .entry.is-active", ".live-transcript-dock .entry.is-active :is(.line.recognized, .line.translated, .entry-placeholder)", press: false));

            // A profile's Delete…, then the solid button of the question it opens.
            Assert.True(Open(page, ".profile-list .profile-more", ".profile-row-menu") > 0, "No profile actions");
            found.AddRange(Operated(page, where, ".profile-row-menu .menu-item.is-danger", ".profile-row-menu .menu-item.is-danger"));
            Open(page, ".profile-list .profile-more", ".profile-row-menu");
            var delete = page.Evaluate<Spot>("tpContrast.spot('.profile-row-menu .menu-item.is-danger')");
            page.Move(delete.X, delete.Y);
            page.Press(delete.X, delete.Y);
            page.Release(delete.X, delete.Y);
            found.AddRange(Operated(page, where, "#confirm-profile-deletion", "#confirm-profile-deletion"));
            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void A_setup_count_and_a_refusals_remedy_link_stay_readable_at_rest_hovered_and_pressed(string theme, int width, int height)
    {
        // No virtual audio device: Session counts what is left to set up, and the pass-through hotkey is refused with
        // a link to what to install.
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(false);
        Assert.True(app.Settings.ChooseTheme(Choice(theme)).IsSaved);
        app.PageLoaded();
        app.Settle();
        var steps = app.Sent.Select(Deliver).ToList();
        var before = app.Sent.Count;
        app.Tap(KeyboardKey.F9);
        app.Settle();
        steps.AddRange(app.Sent.Skip(before).Select(Deliver));

        var faults = OperateAtCssViewport(width, height, [.. steps], Script, page =>
        {
            var where = $"{theme} {width}x{height}";
            var found = Operated(page, where, "#nav-session", "#nav-session-left");
            Assert.True(Open(page, "#engine-chip", "#engine-menu") > 0, "The engine menu did not open");
            found.AddRange(Operated(page, where, "#engine-menu-gemini", "#engine-menu-gemini .menu-cause"));
            page.Key("Escape", 27);

            // Session's setup rows carry the lacks there; on another view the refusal lists them itself.
            page.Evaluate<bool>(ControlCensus.Open(["nav-profiles"]));
            found.AddRange(Operated(page, where, ".refusal a[href]", ".refusal a[href]"));
            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Active_transcript_placeholders_capturing_warning_and_engine_menu_details_stay_readable_and_voiced_text_keeps_its_ink(
        string theme, int width, int height)
    {
        using var modelsStorage = new ScratchFolder();
        var source = LocalModelsPage.TwoSetSource();
        LocalModelsPage.Place(source, modelsStorage.Path, LocalModelsPage.FilesOf(source, LocalModelsPage.StandardModel));
        string localModels;
        using (var modelsApp = new AppRig(storage: modelsStorage, openLocalModels: path => LocalModelsPage.OpenTwoSets(path, source), startHidden: true))
        {
            modelsApp.PageLoaded();
            localModels = LocalModelsPage.Latest(modelsApp).ToJsonString();
        }

        // Translating and capturing with nobody recording from CABLE Output, active outgoing/incoming placeholders on
        // Session, a finished voiced line, and an active same-language outgoing entry in the dock.
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.Edge.CableRecording!.Sessions = [];
        Assert.True(app.Settings.ChooseTheme(Choice(theme)).IsSaved);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.PageLoaded();
        app.Advance(TimeSpan.FromMilliseconds(2600));
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        TranscriptEntry[] extra =
        [
            new(2, 1, Direction.Incoming, null, null, null, null),
            new(3, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null,
                TimeSpan.FromMilliseconds(1234), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English),
            new(4, 2, Direction.Outgoing, "Same language waiting to be voiced", null, null, null,
                RecognizedLanguage: Language.English, TranslatedLanguage: Language.English),
        ];
        PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(localModels), .. extra.Select(entry => Deliver(WindowMessages.Entry(entry)))];

        var faults = OperateAtCssViewport(width, height, steps, Script, page =>
        {
            var found = new List<string>();
            var where = $"{theme} {width}x{height}";

            var warning = page.Evaluate<List<Reading>>("tpContrast.words('#session-outgoing-speak.is-capturing #session-outgoing-push-to-talk')");
            var warningInView = page.Evaluate<bool>("""
                (() => {
                  const el = document.querySelector('#session-outgoing-speak.is-capturing #session-outgoing-push-to-talk');
                  const box = el?.getBoundingClientRect();
                  const scroller = el?.closest('.side')?.getBoundingClientRect();
                  return !!box && !!scroller && box.height > 0 && box.top >= Math.max(0, scroller.top) - 0.5 && box.bottom <= Math.min(innerHeight, scroller.bottom) + 0.5;
                })()
                """);
            if (warning.Count == 0 || !warningInView) found.Add($"{where}: capturing cable-unused warning not visible in view");
            found.AddRange(warning.Where(reading => !(reading.Ratio >= 4.5)).Select(reading => $"{where} {reading.Key} \"{reading.Text}\": {reading.Ratio:0.00}:1"));

            var placeholders = page.Evaluate<List<Reading>>("tpContrast.words('#transcript .entry.is-active .entry-placeholder')");
            if (placeholders.Count < 2) found.Add($"{where}: expected outgoing and incoming active placeholders on Session, found {placeholders.Count}");
            found.AddRange(placeholders.Where(reading => !(reading.Ratio >= 4.5)).Select(reading => $"{where} {reading.Key} \"{reading.Text}\": {reading.Ratio:0.00}:1"));

            Assert.True(Open(page, "#engine-chip", "#engine-menu") > 0, "The engine menu did not open");
            found.AddRange(Operated(page, where, "#engine-menu-local", "#engine-menu-local .menu-detail"));
            page.Key("Escape", 27);

            page.ClickId("nav-profiles");
            var dockedVoiced = page.Evaluate<List<Reading>>("tpContrast.words('.live-transcript-dock #entry-4-recognized.voiced-text')");
            if (dockedVoiced.Count == 0) found.Add($"{where}: active same-language docked voiced line not visible");
            found.AddRange(dockedVoiced.Where(reading => !(reading.Ratio >= 4.5)).Select(reading => $"{where} {reading.Key} \"{reading.Text}\": {reading.Ratio:0.00}:1"));
            if (height >= 580 && !page.Evaluate<bool>("getComputedStyle(document.getElementById('entry-4-recognized')).color === getComputedStyle(document.getElementById('entry-3-translated')).color"))
            {
                found.Add($"{where}: active same-language docked voiced line lost voiced text ink");
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    // Reads the words at rest, under the pointer, and held down; a press is released away from the control.
    private static List<string> Operated(PointerSession page, string where, string control, string words, bool press = true, bool optional = false)
    {
        var found = new List<string>();
        var spot = page.Evaluate<Spot?>($"tpContrast.spot({Js(control)})");
        if (spot is null)
        {
            if (!optional)
            {
                found.Add($"{where}: no {control} shown");
            }

            return found;
        }

        var away = page.Evaluate<Spot>("tpCensus.neutral()");
        page.Move(away.X, away.Y);
        var states = new List<(string, List<Reading>)> { ("at rest", page.Evaluate<List<Reading>>($"tpContrast.words({Js(words)})")) };
        page.Move(spot.X, spot.Y);
        states.Add(("hovered", page.Evaluate<List<Reading>>($"tpContrast.words({Js(words)})")));
        if (press)
        {
            page.Press(spot.X, spot.Y);
            states.Add(("pressed", page.Evaluate<List<Reading>>($"tpContrast.words({Js(words)})")));
            page.Move(away.X, away.Y);
            page.Release(away.X, away.Y);
        }
        else
        {
            page.Move(away.X, away.Y);
        }

        foreach (var (state, readings) in states)
        {
            if (readings.Count == 0 && !optional)
            {
                found.Add($"{where}: no {words} shown {state}");
            }

            found.AddRange(readings.Where(reading => !(reading.Ratio >= 4.5)).Select(reading => $"{where} {reading.Key} \"{reading.Text}\": {reading.Ratio:0.00}:1 {state}"));
        }

        return found;
    }

    // Opens a menu with a real click on its trigger unless it is open; returns how many items it shows.
    private static int Open(PointerSession page, string trigger, string menu)
    {
        if (page.Evaluate<int>($"tpContrast.items({Js(menu)})") is var shown and > 0)
        {
            return shown;
        }

        var at = page.Evaluate<Spot>($"tpContrast.spot({Js(trigger)})");
        page.Move(at.X, at.Y);
        page.Press(at.X, at.Y);
        page.Release(at.X, at.Y);
        return page.Evaluate<int>($"tpContrast.items({Js(menu)})");
    }

    private static string Js(string text) => JsonSerializer.Serialize(text);

    private static ThemeChoice Choice(string theme) => theme == "dark" ? ThemeChoice.Dark : ThemeChoice.Light;

    // Session's fullest state, translating with two voiced entries; with one outgoing and one incoming still in progress.
    private static PageStep[] Live(string theme, bool inProgress = false)
    {
        PageStep[] steps = ControlCensus.Setup("live", theme);
        if (!inProgress)
        {
            return steps;
        }

        TranscriptEntry[] active =
        [
            new(3, 1, Direction.Outgoing, "左の建物に入った", null, null, null, RecognizedLanguage: Language.Japanese),
            new(4, 1, Direction.Incoming, null, null, null, null),
        ];
        return [.. steps, .. active.Select(entry => Deliver(WindowMessages.Entry(entry)))];
    }

    // Everything present and ready, the outgoing direction off after a voiced utterance, so the headphone test can
    // start; a second profile, so Incoming can take its own.
    private static PageStep[] Ready(string theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.NotNull(app.Settings.CreateProfile("Banter", Language.MandarinChinese, Language.English, "").ProfileId);
        Assert.True(app.Settings.ChooseTheme(Choice(theme)).IsSaved);
        app.PageLoaded();
        app.Settle();
        var voiced = new TranscriptEntry(1, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(1234), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);
        return [.. app.Sent.Select(Deliver), Deliver(WindowMessages.Entry(voiced))];
    }

    private sealed record Spot(double X, double Y);

    private sealed record Reading(string Key, string Text, double Ratio);

    private sealed record Ring(string? Fault, string Key, string Style, double Width, double Offset, bool Teal, bool Inside, double Contrast, double X, double Y);

    private sealed record Knob(string Key, double Off, double On, double Shown, double X, double Y);

    private sealed record Slider(string Key, double Track, double Fill, double TrackLuminanceStep, double Height, string Size, double X, double Y);

    private static readonly string Script = ControlCensus.Inspection + ContrastInspection.Script;
}
