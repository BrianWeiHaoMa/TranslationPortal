using System.Text.Json;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Four layouts drawn whole in both themes, operated in headless Edge with real pointer and keys over the composed app:
/// General's theme choices each show a small window in its theme (G32); every Engines row keeps the engine's name, its
/// local or cloud kind and its readiness whole, the row whose detail is shown told apart from the engine selected (G1),
/// and Cancel download is a bordered button under the progress bar (G2); Voices' Used now heading keeps its icon on its
/// first line (G16); and the six dialogs take desktop margins where the window has room and stay whole and operable
/// where it is short (G16, G24, G31).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class ViewAndDialogLayoutsPageTests
{
    private const string LongProfile = "Quarterly planning with the partner desks in Shanghai and Shenzhen – Mandarin to English";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    [Theory]
    [InlineData("dark", 1280, 800)]
    [InlineData("light", 1280, 800)]
    [InlineData("light", 800, 580)]
    [InlineData("dark", 853, 533)]
    [InlineData("light", 533, 387)]
    public void Theme_swatches_draw_a_small_window_and_each_choice_selects_its_theme_by_pointer(string theme, int width, int height)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(Theme(theme)).IsSaved);
        app.PageLoaded();

        var (faults, chosen) = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("nav-general");
            var found = page.Evaluate<List<string>>("tpLayouts.swatches()");
            var relayed = 0;
            var selected = new List<string>();
            foreach (var choice in new[] { "dark", "light", "match-windows" })
            {
                page.ClickId("theme-option-" + choice);
                relayed = page.Relay(app, relayed);
                selected.Add(page.Evaluate<string>("[...document.querySelectorAll('[data-theme-choice]')].filter((card) => card.getAttribute('aria-checked') === 'true').map((card) => card.dataset.themeChoice).join()"));
                found.AddRange(page.Evaluate<List<string>>("tpLayouts.swatches()").Select(fault => "after choosing " + choice + ": " + fault));
            }

            return (found, selected);
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.Equal(["dark", "light", "match-windows"], chosen);
    }

    public static TheoryData<string, int, int, bool> EngineCases() => new()
    {
        { "dark", 1280, 800, true }, { "light", 1280, 800, true }, { "light", 1280, 800, false }, { "dark", 853, 533, false }, { "light", 853, 533, true },
        { "light", 1152, 800, true },
    };

    [Theory]
    [MemberData(nameof(EngineCases))]
    public void Engine_rows_keep_name_kind_and_readiness_whole_and_mark_the_shown_row_apart_from_the_selected_engine(string theme, int width, int height, bool docked)
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        Assert.True(app.Settings.ChooseTheme(Theme(theme)).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-ROWS"));
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        Assert.Equal("gemini", (string)app.View["engine"]!["name"]!);

        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ReduceMotion();
            page.ClickId("nav-engines");
            Assert.Equal(docked, page.Evaluate<bool>("document.getElementById('live-transcript-dock').getClientRects().length > 0"));
            // The local engine's detail shown while Gemini stays selected: the two marks on two different rows.
            page.ClickId("local-engine-row");
            // Where the brief's sizes leave room the kind shares the name's line; narrower, it may go below, the name whole.
            var beside = width is 1280 or 853 ? "true" : "false";
            var found = page.Evaluate<List<string>>("tpLayouts.engineRows(" + beside + ")");
            var aside = page.Evaluate<double[]>("tpLayouts.centre('#engines-view .page-head h1')");
            page.Move(aside[0], aside[1]);
            var resting = page.Evaluate<string>("getComputedStyle(document.getElementById('local-engine-row')).backgroundImage");
            var middle = page.Evaluate<double[]>("tpLayouts.centre('#local-engine-row')");
            page.Move(middle[0], middle[1]);
            var hovered = page.Evaluate<string>("getComputedStyle(document.getElementById('local-engine-row')).backgroundImage");
            // Held pressed, the shown row's words keep their contrast over the pressed layer.
            page.Press(middle[0], middle[1]);
            found.AddRange(page.Evaluate<JsonElement[]>("tpContrast.words('#local-engine-row :is(.engine-row-name, .tag, .engine-row-readiness)')")
                .Where(word => word.GetProperty("ratio").GetDouble() < 4.5).Select(word => "pressed: " + word));
            page.Release(middle[0], middle[1]);
            page.ClickId("gemini-engine-row");
            found.AddRange(page.Evaluate<List<string>>("tpLayouts.engineRows(" + beside + ")").Select(fault => "Gemini shown: " + fault));
            return (Faults: found, Resting: resting, Hovered: hovered,
                Words: page.Evaluate<string[]>("['local', 'gemini'].flatMap((name) => ['.engine-row-name', '.tag', '.engine-row-readiness'].map((part) => document.querySelector('#' + name + '-engine-row ' + part).textContent))"),
                Marked: page.Evaluate<string[]>("[...document.querySelectorAll('.engine-row')].filter((row) => !row.querySelector('.engine-row-mark').hidden).map((row) => row.dataset.engine)"));
        });

        Assert.True(seen.Faults.Count == 0, string.Join("\n", seen.Faults));
        Assert.Equal(["Local engine", "Local", "Ready", "Gemini", "Cloud", "Ready"], seen.Words);
        Assert.Equal(["gemini"], seen.Marked);
        Assert.NotEqual(seen.Resting, seen.Hovered);
    }

    [Theory]
    [InlineData("light", 1152, 800)]
    [InlineData("dark", 853, 533)]
    [InlineData("light", 800, 580)]
    public void A_long_readiness_and_Selected_stay_whole_on_the_selected_engines_row(string theme, int width, int height)
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        Assert.True(app.Settings.ChooseTheme(Theme(theme)).IsSaved);
        app.PageLoaded();
        app.Settle();

        var (faults, readiness) = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("nav-engines");
            page.ClickId("local-engine-row");
            return (page.Evaluate<List<string>>("tpLayouts.engineRows(false)"), page.Evaluate<string>("document.querySelector('#local-engine-row .engine-row-readiness').textContent"));
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.Equal("Not downloaded", readiness);
    }

    [Theory]
    [InlineData("dark", 1280, 800)]
    [InlineData("light", 800, 580)]
    [InlineData("dark", 853, 533)]
    public async Task Cancel_download_is_a_bordered_button_under_the_progress_bar_and_a_click_cancels_the_download(string theme, int width, int height)
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        Assert.True(app.Settings.ChooseTheme(Theme(theme)).IsSaved);
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        WaitFor(app, state => state["arrivedBytes"] is not null && (long)state["arrivedBytes"]! > 40_000);

        var (faults, intents) = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("nav-engines");
            page.ClickId("local-engine-row");
            var found = page.Evaluate<List<string>>("tpLayouts.cancelDownload()");
            page.ClickId("cancel-local-models-download");
            var posted = page.Intents();
            page.Relay(app, 0);
            return (found, posted);
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.Equal("cancel-local-models-download", JsonDocument.Parse(Assert.Single(intents)).RootElement.GetProperty("name").GetString());
        WaitFor(app, state => state["arrivedBytes"] is null);
    }

    [Theory]
    [InlineData("dark", 1280, 800)]
    [InlineData("light", 800, 580)]
    [InlineData("dark", 800, 580)]
    [InlineData("light", 533, 387)]
    public void Used_now_keeps_its_icon_on_the_first_line_of_a_long_profiles_heading(string theme, int width, int height)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(Theme(theme)).IsSaved);
        app.MakeEverythingPresent();
        var created = app.Settings.CreateProfile(LongProfile, Language.English, Language.MandarinChinese, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();

        var heading = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("nav-voices");
            return page.Evaluate<Dictionary<string, JsonElement>>("tpLayouts.usedNow()");
        });

        Assert.Equal("Used now, with " + LongProfile, heading["title"].GetString());
        if (width < 1280)
        {
            Assert.True(heading["lines"].GetInt32() >= 2, "The heading does not wrap here, so the check shows nothing: " + heading["lines"]);
        }

        var iconMiddle = (heading["iconTop"].GetDouble() + heading["iconBottom"].GetDouble()) / 2;
        Assert.InRange(iconMiddle, heading["firstTop"].GetDouble(), heading["firstBottom"].GetDouble());
        Assert.True(heading["iconRight"].GetDouble() <= heading["headingLeft"].GetDouble() + 0.5, "The icon is not beside the heading.");
    }

    public static TheoryData<string, string, int, int> DialogCases()
    {
        var cases = new TheoryData<string, string, int, int>();
        foreach (var dialog in new[] { "profile-editor", "profile-delete", "import-pending", "quit-question", "close-to-tray-question", "conversation-context" })
        {
            cases.Add(dialog, "dark", 1280, 800);
            cases.Add(dialog, "light", 800, 580);
            cases.Add(dialog, "dark", 533, 387);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(DialogCases))]
    public void Dialogs_take_desktop_margins_where_roomy_and_stay_whole_and_operable_where_short_mid_call(string dialog, string theme, int width, int height)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(Theme(theme)).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.CreateProfile("Partner desk", Language.Japanese, Language.English, "").IsSaved);
        if (dialog == "close-to-tray-question")
        {
            app.Edge.AddProcess(100, 0, 200, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
            app.Settle();
            Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
            Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        }

        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        // One voiced utterance: the transcript docks and the conversation has something to remember.
        app.Hold();
        app.Steps.EndRecognize("一つ目");
        app.Steps.EndTranslate("First");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        app.Settle();
        var question = dialog switch
        {
            "quit-question" => Asked(app, () => app.Host.HoldClose(CloseReason.UserClosing)),
            "close-to-tray-question" => Asked(app, () => app.Host.HoldCloseToTray()),
            _ => null,
        };
        var state = question is null ? app.Sent.ToList() : app.Sent.Take(app.Sent.Count - 1).ToList();

        var seen = OperateAtCssViewport(width, height, [.. state.Select(Deliver)], Script, page =>
        {
            page.ReduceMotion();
            OpenDialog(page, dialog, question);
            var opened = page.Evaluate<Dictionary<string, JsonElement>>("tpLayouts.dialog(" + JsonSerializer.Serialize(dialog) + ")");
            var last = opened["last"].GetString()!;
            for (var tabs = 0; tabs < 60 && page.Evaluate<string>("document.activeElement.id") != last; tabs++)
            {
                page.Key("Tab", 9);
            }

            var reached = page.Evaluate<Dictionary<string, JsonElement>>("tpLayouts.reach(" + JsonSerializer.Serialize(last) + ")");
            var middle = page.Evaluate<double[]>("tpLayouts.centre('#" + last + "')");
            var before = page.Intents().Length;
            page.Move(middle[0], middle[1]);
            page.Press(middle[0], middle[1]);
            page.Release(middle[0], middle[1]);
            var answered = page.Intents().Length > before
                || !page.Evaluate<bool>("!!document.getElementById(" + JsonSerializer.Serialize(dialog) + ")?.checkVisibility()");
            return (Opened: opened, Last: last, Reached: reached, Answered: answered);
        });

        var opened = seen.Opened;
        Assert.True(opened["shown"].GetBoolean(), dialog + " did not open.");
        Assert.True(opened["within"].GetBoolean(), dialog + " is cut by its container or the window: " + opened["where"]);
        // Where the window has room the dialog opens at its top; a 150 % small window scrolls the profile editor to its focused context box.
        Assert.True(height < 580 || opened["bodyScroll"].GetDouble() == 0, dialog + " opened scrolled " + opened["bodyScroll"] + " px: " + opened["bodyRoom"] + " " + opened["where"]);
        var padding = opened["padding"].EnumerateArray().Select(side => side.GetDouble()).ToArray();
        // A whole-window question takes desktop margins from 520 px high; a dialog over a pane needs a roomy window and pane.
        var roomy = width == 1280 || (height >= 520 && dialog is "quit-question" or "close-to-tray-question");
        if (roomy)
        {
            Assert.Equal([20.0, 24.0, 20.0, 24.0], padding);
            Assert.Equal(14, opened["gap"].GetDouble());
            // The questions and confirmations end in a footer ruled off from their words; the context's Close sits in its title row.
            Assert.Equal(dialog == "conversation-context" ? -1 : 1, opened["rule"].GetDouble());
        }
        else
        {
            Assert.True(padding[0] <= 12 && padding[2] <= 12, dialog + " keeps desktop margins on a short window: " + string.Join(", ", padding));
        }

        if (dialog == "profile-editor" && height == 580)
        {
            Assert.True(opened["contextShown"].GetDouble() >= 40, "The context box shows " + opened["contextShown"] + " px.");
        }

        Assert.True(seen.Reached["focused"].GetBoolean(), seen.Last + " is not reached by Tab.");
        Assert.True(seen.Reached["hit"].GetBoolean(), seen.Last + " is covered or outside the window: " + seen.Reached["where"]);
        Assert.True(seen.Answered, seen.Last + " did nothing when clicked.");
    }

    [Fact]
    public void The_profile_editors_buttons_move_smoothly_as_the_pane_under_it_grows_one_pixel_at_a_time()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();

        var steps = OperateAtCssViewport(1050, 600, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            var found = new List<string>();
            double? before = null;
            // A dock growing under the dialog shortens its pane a pixel at a time, as a window a pixel shorter does.
            for (var height = 600; height <= 720; height++)
            {
                page.ResizeViewport(1050, height);
                var place = page.Evaluate<double[]>("(() => { const pane = document.getElementById('profile-editor-scrim').getBoundingClientRect();"
                    + " const save = document.getElementById('save-profile').getBoundingClientRect(); return [pane.bottom - save.bottom, pane.height]; })()");
                if (before is double last && Math.Abs(place[0] - last) > 2)
                {
                    found.Add($"at {height} px high (pane {place[1]:0.#} px) Save moved {place[0] - last:0.#} px against the pane's foot");
                }

                before = place[0];
            }

            return found;
        });

        Assert.True(steps.Count == 0, string.Join("\n", steps));
    }

    [Fact]
    public void The_dialog_footers_rule_shows_only_with_room_above_the_buttons_as_the_pane_grows()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Settle();

        var seen = OperateAtCssViewport(1280, 600, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            var crowded = new List<string>();
            var ruledAt = new List<double>();
            for (var height = 600; height <= 720; height++)
            {
                page.ResizeViewport(1280, height);
                // Any drawn border counts as shown, transparent included: a Windows contrast theme paints its colour over.
                var place = page.Evaluate<double[]>("(() => { const pane = document.querySelector('.view-content').getBoundingClientRect().height;"
                    + " const style = getComputedStyle(document.querySelector('#profile-editor .dialog-actions'));"
                    + " const shown = !['none', 'hidden'].includes(style.borderTopStyle) && parseFloat(style.borderTopWidth) > 0 ? 1 : 0;"
                    + " return [pane, shown, parseFloat(style.paddingTop)]; })()");
                if (place[0] < 520 || place[0] > 600)
                {
                    continue;
                }

                if (place[1] == 1)
                {
                    ruledAt.Add(place[0]);
                    if (place[2] < 6)
                    {
                        crowded.Add($"pane {place[0]:0.##} px: the rule sits {place[2]:0.##} px above the buttons");
                    }
                }
            }

            return (Crowded: crowded, RuledAt: ruledAt);
        });

        Assert.True(seen.Crowded.Count == 0, string.Join("\n", seen.Crowded));
        // The rule still separates the footer once the pane has room.
        Assert.Contains(seen.RuledAt, pane => pane >= 590);
    }

    private static ThemeChoice Theme(string theme) => theme == "dark" ? ThemeChoice.Dark : ThemeChoice.Light;

    private static string Asked(AppRig app, Func<bool> hold)
    {
        var before = app.Sent.Count;
        app.WindowThread.Run(() => Assert.True(hold()));
        app.Settle();
        return Assert.Single(app.Sent.Skip(before));
    }

    // Each dialog opened as a user opens it: by pointer from its view, or by the host's question arriving.
    private static void OpenDialog(PointerSession page, string dialog, string? question)
    {
        switch (dialog)
        {
            case "profile-editor":
                page.ClickId("profile-chip");
                page.ClickId("profile-menu-edit");
                break;
            case "profile-delete":
                page.ClickId("nav-profiles");
                page.ClickId("profile-more-1");
                page.ClickId("delete-profile-1");
                break;
            case "import-pending":
                page.ClickId("nav-general");
                page.Deliver(SettingsImportMessages.State(new("backup.tpsettings",
                    [.. Enumerable.Range(1, 12).Select(number => new SettingsDifference("Profiles", $"Profile {number}", "Not on this PC", "Added, Japanese to English"))],
                    Notice: null)));
                break;
            case "conversation-context":
                page.ClickId("conversation-context-open");
                break;
            default:
                page.Deliver(question!);
                break;
        }
    }

    private static readonly string Script = ControlCensus.Inspection + ContrastInspection.Script + """
        window.tpLayouts = (() => {
          const box = (element) => element.getBoundingClientRect();
          const shown = (element) => !!element && element.getClientRects().length > 0 && element.checkVisibility({ visibilityProperty: true });
          const px = (value) => parseFloat(value) || 0;
          const where = () => innerWidth + 'x' + innerHeight;
          // A token as the browser resolves it, for comparing with computed colours.
          const resolved = (name, property) => {
            const probe = document.createElement('i');
            probe.style[property] = 'var(' + name + ')';
            document.body.append(probe);
            const value = getComputedStyle(probe)[property];
            probe.remove();
            return value;
          };
          const shadows = (value) => value === 'none' ? [] : value.split(/,(?![^(]*\))/).map((part) => part.trim());
          const ringed = (style, teal) => shadows(style.boxShadow).some((shadow) => shadow.includes(teal) && !shadow.includes('inset'))
            || ['Top', 'Right', 'Bottom', 'Left'].some((side) => style['border' + side + 'Color'] === teal && px(style['border' + side + 'Width']) > 0)
            || (style.outlineStyle !== 'none' && px(style.outlineWidth) > 0 && style.outlineColor === teal);
          const centre = (selector) => { const b = box(document.querySelector(selector)); return [b.left + b.width / 2, b.top + b.height / 2]; };

          function swatches() {
            const faults = [];
            const darkBg = resolved('--swatch-dark-bg', 'color');
            const lightBg = resolved('--swatch-light-bg', 'color');
            const card = box(document.querySelector('.appearance-card'));
            // Appearance's height budget where General must fit unscrolled; at raised text size the page scrolls.
            if (innerWidth >= 800 && card.height > (innerHeight >= 800 ? 90 : 130)) faults.push(where() + ': Appearance is ' + card.height + ' px tall');
            for (const swatch of document.querySelectorAll('.theme-swatch')) {
              const choice = swatch.closest('[data-theme-choice]');
              const name = choice.dataset.themeChoice;
              if (!shown(swatch)) { faults.push(name + ': no picture'); continue; }
              const b = box(swatch);
              const style = getComputedStyle(swatch);
              const inner = getComputedStyle(swatch, '::after');
              const outer = px(style.borderTopLeftRadius);
              const innerRadius = px(inner.borderTopLeftRadius);
              const insideHeight = b.height - 2 - px(inner.top) - px(inner.bottom);
              const insideWidth = b.width - 2 - px(inner.left) - px(inner.right);
              // A window, not a pill: corners small against the box, the panel's corners smaller still and inset on every side.
              if (b.width < 42 || b.width > 52 || b.height < 26 || b.height > 34) faults.push(name + ': picture ' + b.width + 'x' + b.height);
              if (b.width / b.height < 1.4 || b.width / b.height > 1.8) faults.push(name + ': picture stretched ' + b.width + 'x' + b.height);
              if (outer <= 0 || outer > b.height * 0.18) faults.push(name + ': outer corner ' + outer + ' px on a ' + b.height + ' px box');
              if (innerRadius <= 0 || innerRadius >= outer || innerRadius > insideHeight * 0.2) faults.push(name + ': panel corner ' + innerRadius + ' px, outer ' + outer + ', panel ' + insideHeight + ' px tall');
              if (['top', 'right', 'bottom', 'left'].some((side) => px(inner[side]) < 2)) faults.push(name + ': panel touches the edge');
              if (insideWidth < 16 || insideHeight < 12) faults.push(name + ': panel ' + insideWidth + 'x' + insideHeight);
              if (px(style.borderTopWidth) < 1) faults.push(name + ': no edge');
              const radio = box(choice.querySelector('.radio'));
              const label = box(choice.querySelector('.choice-title'));
              if (b.right > Math.min(radio.left, label.left) + 0.5) faults.push(name + ': picture not before the radio and its name');
              if (Math.abs((b.top + b.bottom) / 2 - (label.top + label.bottom) / 2) > 3) faults.push(name + ': picture not level with its name');
              if (name === 'match-windows') {
                // Two halves split upright, dark left and light right, the panel split the same way.
                const image = style.backgroundImage;
                const halves = image.startsWith('linear-gradient(90deg') && image.indexOf(darkBg) >= 0 && image.indexOf(lightBg) > image.indexOf(darkBg) && image.includes('50%');
                if (!halves) faults.push(name + ': not two upright halves: ' + image);
                if (!inner.backgroundImage.startsWith('linear-gradient(90deg')) faults.push(name + ': panel not split upright: ' + inner.backgroundImage);
              }
            }
            return faults;
          }

          function engineRows(besideRequired) {
            const faults = [];
            const teal = resolved('--teal', 'color');
            const raised = resolved('--surface-2', 'backgroundColor');
            for (const row of document.querySelectorAll('.engine-row')) {
              const name = row.dataset.engine;
              const title = row.querySelector('.engine-row-name');
              const tag = row.querySelector('.tag');
              const readiness = row.querySelector('.engine-row-readiness');
              const mark = row.querySelector('.engine-row-mark');
              const rowBox = box(row);
              for (const part of [title, readiness, tag]) {
                if (part.scrollWidth > part.clientWidth + 0.5) faults.push(where() + ' ' + name + ': "' + part.textContent + '" cut');
                if (box(part).right > rowBox.right + 0.5) faults.push(where() + ' ' + name + ': "' + part.textContent + '" leaves its row');
              }
              const t = box(title);
              const kind = box(tag);
              const besideName = (kind.top + kind.bottom) / 2 >= t.top && (kind.top + kind.bottom) / 2 <= t.bottom;
              if (besideRequired && !besideName) faults.push(name + ': the kind is not beside the name');
              if (!besideName && kind.top < t.bottom - 0.5) faults.push(name + ': the kind overlaps the name');
              if (box(readiness).top < t.bottom - 0.5) faults.push(name + ': the readiness shares the name\u2019s line');
              if (!mark.hidden) {
                const m = box(mark);
                if (m.top < t.bottom - 0.5) faults.push(name + ': Selected shares the name\u2019s line');
                const r = box(readiness);
                if (m.left < r.right - 0.5 && r.left < m.right - 0.5 && m.top < r.bottom - 0.5 && r.top < m.bottom - 0.5) faults.push(name + ': Selected overlaps the readiness');
                if (m.right > rowBox.right + 0.5 || mark.scrollWidth > mark.clientWidth + 0.5) faults.push(name + ': Selected cut');
              }
              const style = getComputedStyle(row);
              if (ringed(style, teal)) faults.push(name + ': a teal ring around the row: ' + style.boxShadow + ' / ' + style.borderColor);
              if (row.getAttribute('aria-current') === 'true') {
                const edge = shadows(style.boxShadow).some((shadow) => shadow.includes(teal) && shadow.includes('inset') && /3px 0px 0px/.test(shadow));
                if (!edge) faults.push(name + ': the shown row has no 3 px teal edge: ' + style.boxShadow);
                if (style.backgroundColor !== raised) faults.push(name + ': the shown row is not raised: ' + style.backgroundColor);
              } else if (shadows(style.boxShadow).some((shadow) => shadow.includes(teal))) {
                faults.push(name + ': a row not shown has the teal edge');
              }
            }
            for (const card of document.querySelectorAll('.engine-card')) {
              if (shown(card) && ringed(getComputedStyle(card), teal)) faults.push(card.id + ': a second teal ring around the detail');
            }
            return faults;
          }

          function cancelDownload() {
            const faults = [];
            const button = document.getElementById('cancel-local-models-download');
            const progress = document.getElementById('local-model-progress');
            button.scrollIntoView({ block: 'nearest' });
            if (!shown(button) || button.disabled) return ['Cancel download is not offered'];
            if (!shown(progress)) faults.push('no progress bar');
            const style = getComputedStyle(button);
            const colour = style.borderTopColor;
            const transparent = colour === 'transparent' || /rgba\([^)]*,\s*0\)$/.test(colour);
            if (px(style.borderTopWidth) < 1 || transparent || colour === getComputedStyle(button.closest('.card')).backgroundColor) faults.push('Cancel download has no visible border: ' + style.border);
            const b = box(button);
            if (Math.abs(b.left - box(progress).left) > 1) faults.push('Cancel download starts at ' + b.left + ', the progress bar at ' + box(progress).left);
            if (b.top < box(progress).bottom) faults.push('Cancel download is not under the progress bar');
            const hit = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
            if (!button.contains(hit)) faults.push('Cancel download is covered by ' + (hit && (hit.id || hit.className)));
            return faults;
          }

          function usedNow() {
            const head = document.querySelector('.voices-summary-card .card-head');
            const icon = box(head.querySelector('.icon'));
            const heading = head.querySelector('h2');
            const range = document.createRange();
            range.selectNodeContents(heading);
            const rects = [...range.getClientRects()].filter((rect) => rect.width > 0);
            const tops = [...new Set(rects.map((rect) => Math.round(rect.top)))];
            const first = rects.filter((rect) => Math.round(rect.top) === Math.min(...tops));
            return {
              title: heading.textContent, lines: tops.length, iconTop: icon.top, iconBottom: icon.bottom, iconRight: icon.right,
              headingLeft: box(heading).left, firstTop: Math.min(...first.map((rect) => rect.top)), firstBottom: Math.max(...first.map((rect) => rect.bottom)),
            };
          }

          function dialog(id) {
            const element = document.getElementById(id);
            const style = getComputedStyle(element);
            const actions = element.querySelector(':scope > .dialog-actions');
            const container = box(element.parentElement);
            const b = box(element);
            const within = b.top >= Math.max(0, container.top) - 0.5 && b.left >= Math.max(0, container.left) - 0.5
              && b.bottom <= Math.min(innerHeight, container.bottom) + 0.5 && b.right <= Math.min(innerWidth, container.right) + 0.5;
            const body = element.querySelector('.dialog-body');
            const context = document.getElementById('profile-context');
            let contextShown = -1;
            if (id === 'profile-editor' && context) {
              const c = box(context);
              const visible = box(body);
              contextShown = Math.max(0, Math.min(c.bottom, visible.bottom) - Math.max(c.top, visible.top));
            }
            const actionStyle = actions && getComputedStyle(actions);
            return {
              shown: shown(element), within, where: where() + ' dialog ' + JSON.stringify(b) + ' in ' + JSON.stringify(container),
              padding: [style.paddingTop, style.paddingRight, style.paddingBottom, style.paddingLeft].map(px), gap: px(style.rowGap),
              rule: actions ? (actionStyle.borderTopStyle === 'solid' ? px(actionStyle.borderTopWidth) : 0) : -1,
              last: [...(actions || element).querySelectorAll('button')].filter((button) => shown(button) && !button.disabled).at(-1).id,
              bodyScroll: body ? body.scrollTop : 0, contextShown,
              bodyRoom: body ? body.clientHeight + ' of ' + body.scrollHeight + ', focus ' + document.activeElement.id : '',
            };
          }

          function reach(id) {
            const button = document.getElementById(id);
            const b = box(button);
            const x = b.left + b.width / 2;
            const y = b.top + b.height / 2;
            const hit = x >= 0 && y >= 0 && x <= innerWidth && y <= innerHeight ? document.elementFromPoint(x, y) : null;
            return { focused: document.activeElement === button, hit: !!hit && button.contains(hit), where: where() + ' ' + JSON.stringify(b) + ' hit ' + (hit && (hit.id || hit.className)) };
          }

          return { swatches, engineRows, cancelDownload, usedNow, dialog, reach, centre };
        })();
        """;
}
