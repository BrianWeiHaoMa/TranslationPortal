using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's setup list tells the whole truth and leads to the fix (G3, G20, G21, P1, N1): the Engine row reaches the
/// cloud key in one click, a key that could not be checked reads "Unchecked" wherever the cloud engine reads ready and
/// still counts as ready, and an installed virtual microphone names the step left in the call app by Windows' name for
/// it. Through the composed app and headless Edge.
/// </summary>
public sealed class SetupRowsLeadToTheFixPageTests
{
    private static readonly string NoKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);
    private static readonly string UncheckedKey = EngineMessages.CloudKey(EngineName.Gemini, new(true, false, "wxyz"), false, null);
    private static readonly string CheckedKey = EngineMessages.CloudKey(EngineName.Gemini, new(true, true, "wxyz"), false, null);

    // A first run: devices chosen, no profile needed for the Engine row, the local models not downloaded.
    private static List<PageStep> FirstRun(AppRig app, string key)
    {
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        return [.. app.Sent.Select(Deliver), Deliver(key)];
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Use_Gemini_reaches_the_key_field_in_one_click_in_view_and_focused(int width, int height)
    {
        using var app = new AppRig();
        var steps = FirstRun(app, NoKey);
        RunInFrame(width, height, [
            .. steps,
            Inspect(new { op = "row", id = "engine", words = "not downloaded", buttons = new[] { "Use Gemini" } }),
            Click("use-gemini-from-setup"),
            Inspect(new { op = "landed", view = "engines-view", focus = "gemini-key" }),
        ], Script);
    }

    [Fact]
    public void With_a_key_stored_and_the_local_engine_unready_Use_Gemini_lands_on_the_control_selecting_Gemini()
    {
        using var app = new AppRig();
        var steps = FirstRun(app, CheckedKey);
        var run = RunInFrame(800, 580, [
            .. steps,
            Click("use-gemini-from-setup"),
            Inspect(new { op = "landed", view = "engines-view", focus = "select-gemini" }),
            Click("select-gemini"),
        ], Script);
        Assert.Contains(Intents(run), intent => (string?)JsonNode.Parse(intent)!["name"] == "choose-engine");
    }

    [Fact]
    public void Use_Gemini_follows_the_Engine_line_so_the_strip_leads_on_once_Gemini_is_ready()
    {
        using var app = new AppRig();
        var steps = FirstRun(app, NoKey);
        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        app.Settle();
        var profileMissing = app.View.ToJsonString();
        // Gemini selected and ready once its key is stored, as the host's view then says.
        var gemini = JsonNode.Parse(profileMissing)!;
        gemini["engine"] = new JsonObject
        {
            ["name"] = "gemini",
            ["label"] = "Gemini",
            ["isLocal"] = false,
            ["ready"] = true,
            ["unreadyReason"] = null,
            ["savedName"] = "gemini",
            ["preparingSubject"] = null,
        };
        var outgoing = gemini["outgoing"]!["translatingLacks"]!.AsArray();
        foreach (var lack in outgoing.Where(lack => (string?)lack == "engine-not-ready").ToList()) outgoing.Remove(lack);
        var geminiReady = gemini.ToJsonString();

        RunInFrame(800, 580, [
            .. steps,
            Deliver(profileMissing),
            Click("use-gemini-from-setup"),
            Inspect(new { op = "landed", view = "engines-view", focus = "gemini-key" }),
            Deliver(UncheckedKey),
            Deliver(geminiReady),
            // The Engine row is ready under Gemini; the strip on Engines says so and offers the next line.
            Inspect(new { op = "strip", done = "Engine ready", next = "Next: Profile" }),
        ], Script);
    }

    [Fact]
    public void An_unchecked_key_on_the_selected_cloud_engine_reads_Unchecked_in_amber_and_still_counts_as_ready()
    {
        using var app = new AppRig();
        // The headphones still missing keep the setup list in sight; translating does not need them (G21).
        app.MakeEverythingPresent();
        app.Gemini.SetReady(true);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.PageLoaded();
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini" && (bool)view["engine"]!["ready"]!);
        var steps = app.Sent.Select(Deliver).ToList();

        var run = RunInFrame(1280, 800, [
            .. steps,
            Deliver(UncheckedKey),
            Inspect(new { op = "caution", setup = true, chip = true, menuGemini = true, pill = true }),
            Click("start-call"),
            Click("nav-engines"),
            Inspect(new { op = "caution", setup = false, chip = true, menuGemini = true, pill = true }),
            Deliver(CheckedKey),
            Inspect(new { op = "none" }),
            Deliver(NoKey),
            Inspect(new { op = "none" }),
        ], Script);
        Assert.Equal(1, SendIntents(app, RunInFrame(1280, 800, [.. steps, Deliver(UncheckedKey), Click("start-call")], Script), 900));
        Assert.Equal("translating", app.Mode);
        Assert.Contains(Intents(run), intent => (string?)JsonNode.Parse(intent)!["name"] == "outgoing-mode");
    }

    [Fact]
    public void With_the_local_engine_selected_an_unchecked_cloud_key_shows_only_on_Gemini_in_the_menu()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);

        RunInFrame(1280, 800, [
            .. app.Sent.Select(Deliver),
            Deliver(UncheckedKey),
            Inspect(new { op = "caution", setup = false, chip = false, menuGemini = true, pill = true }),
        ], Script);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    // 1024×640 at 125% text size: the window's zoom leaves this many CSS pixels.
    [InlineData(819, 512)]
    public void An_installed_virtual_microphone_names_the_call_app_step_by_Windows_name_and_its_button_only_instructs(
        int width, int height)
    {
        using var app = new AppRig();
        var steps = FirstRun(app, NoKey);
        var view = JsonNode.Parse(app.View.ToJsonString())!;
        Assert.True((bool)view["virtualMicrophone"]!["present"]!);
        view["virtualMicrophone"]!["name"] = "Line 1 (Virtual Audio Cable Example)";

        var run = RunInFrame(width, height, [
            .. steps,
            Deliver(view.ToJsonString()),
            Inspect(new { op = "row", id = "virtual-microphone", words = "Installed · set Line 1 (Virtual Audio Cable Example) in your call app",
                buttons = new[] { "Call app steps" } }),
            Inspect(new { op = "fit" }),
            Click("setup-virtual-microphone"),
            Inspect(new { op = "landed", view = "audio-devices-view", focus = "virtual-microphone-heading", shows = "audio-virtual-mic-present-box" }),
        ], Script);
        Assert.Empty(Intents(run));
    }

    private static readonly string Script = """
        function shownView() {
          return document.querySelector('.rail [data-view][aria-current="page"]')?.dataset.view;
        }
        function visible(element) {
          return Boolean(element) && !element.closest('[hidden]') && element.getClientRects().length > 0;
        }
        function inViewport(element) {
          const box = element.getBoundingClientRect();
          return box.top >= -0.5 && box.left >= -0.5 && box.bottom <= innerHeight + 0.5 && box.right <= innerWidth + 0.5;
        }
        function amber(element) {
          const probe = document.createElement('span');
          probe.style.color = 'var(--amber)';
          document.body.append(probe);
          const wanted = getComputedStyle(probe).color;
          probe.remove();
          return getComputedStyle(element).color === wanted;
        }
        function texts() {
          return {
            setup: document.getElementById('setup-engine-state')?.textContent ?? null,
            chip: visible(document.getElementById('engine-readiness')) ? document.getElementById('engine-readiness').textContent : '',
            pill: document.getElementById('gemini-engine-readiness').textContent,
          };
        }
        function menuItem(name) {
          const chip = document.getElementById('engine-chip');
          chip.click();
          const item = document.getElementById('engine-menu-' + name);
          const cause = item?.querySelector('.menu-cause');
          const words = cause ? cause.textContent : '';
          const colour = cause ? amber(cause) : false;
          chip.click();
          return { words, colour };
        }
        function inspectPage(expected) {
          if (expected.op === 'row') {
            const button = document.getElementById('setup-' + expected.id);
            const row = button.closest('li');
            if (!visible(row)) throw Error('Row ' + expected.id + ' hidden');
            const words = document.getElementById('setup-' + expected.id + '-state').textContent;
            if (!words.includes(expected.words)) throw Error('Row says ' + words);
            const shown = [...row.querySelectorAll('button')].filter(visible).map(b => b.textContent.trim());
            for (const wanted of expected.buttons) {
              if (!shown.some(text => text.startsWith(wanted))) throw Error('Buttons are ' + JSON.stringify(shown));
            }
          } else if (expected.op === 'landed') {
            if (shownView() !== expected.view) throw Error('On ' + shownView());
            const focused = document.activeElement;
            if (focused?.id !== expected.focus) throw Error('Focus on ' + focused?.outerHTML.slice(0, 120));
            if (!inViewport(focused)) throw Error(expected.focus + ' outside the viewport: ' + JSON.stringify(focused.getBoundingClientRect()));
            if (expected.shows) {
              const shows = document.getElementById(expected.shows);
              const box = shows.getBoundingClientRect();
              if (!visible(shows) || box.top > innerHeight - 20) throw Error(expected.shows + ' not in view: ' + JSON.stringify(box));
            }
          } else if (expected.op === 'strip') {
            const strip = document.getElementById('setup-return');
            if (!visible(strip) || !strip.innerText.includes(expected.done)) throw Error('Strip: ' + strip.innerText);
            const next = document.getElementById('setup-return-next');
            if (!visible(next) || next.textContent !== expected.next) throw Error('Next: ' + next.textContent);
          } else if (expected.op === 'caution') {
            const now = texts();
            if (expected.setup) {
              const state = document.getElementById('setup-engine-state');
              if (now.setup !== 'Unchecked' || !amber(state)) throw Error('Setup row: ' + now.setup);
              if (!state.closest('li').classList.contains('is-ready')) throw Error('Unchecked row counted as not ready');
              if (visible(document.getElementById('nav-session-left'))) {
                const left = document.getElementById('nav-session-left-count').textContent;
                if (left !== String(document.querySelectorAll('#session-readiness li:not(.is-ready)').length)) throw Error('Count ' + left);
              }
              if (!visible(document.getElementById('start-call'))) throw Error('Start translating withheld');
            }
            if (expected.chip) {
              if (now.chip !== 'Unchecked' || !amber(document.getElementById('engine-readiness'))) throw Error('Chip: ' + now.chip);
            } else if (now.chip !== '') throw Error('Chip shows ' + now.chip + ' for the local engine');
            if (expected.pill) {
              const pill = document.getElementById('gemini-engine-readiness');
              if (now.pill !== 'Unchecked' || !amber(pill)) throw Error('Pill: ' + now.pill);
            }
            const gemini = menuItem('gemini');
            if (expected.menuGemini && (gemini.words !== 'Unchecked' || !gemini.colour)) throw Error('Menu Gemini: ' + JSON.stringify(gemini));
            const local = menuItem('local');
            if (local.words === 'Unchecked') throw Error('Menu local reads Unchecked');
            if ([...document.querySelectorAll('body *')].some(el => visible(el) && el.children.length === 0
              && el.textContent.trim() === 'Ready' && el.closest('#gemini-engine-card'))) throw Error('Ready beside the unchecked key');
          } else if (expected.op === 'none') {
            const bodyText = document.body.innerText;
            const menu = menuItem('gemini');
            if (bodyText.includes('Unchecked') || menu.words === 'Unchecked') throw Error('Unchecked still shown');
          } else if (expected.op === 'fit') {
            const list = document.getElementById('session-readiness');
            const bounds = list.getBoundingClientRect();
            for (const element of list.querySelectorAll('li > div, li > button, li span, li strong')) {
              if (!visible(element)) continue;
              const box = element.getBoundingClientRect();
              if (box.left < bounds.left - 0.5 || box.right > bounds.right + 0.5) {
                throw Error((element.id || element.textContent) + ' outside the list: ' + JSON.stringify(box) + ' in ' + JSON.stringify(bounds));
              }
              if (element.scrollWidth > element.clientWidth + 1 && getComputedStyle(element).overflow !== 'visible') {
                throw Error((element.id || element.textContent) + ' cut');
              }
            }
          }
        }
        """;
}
