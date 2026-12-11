using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class StatusHeaderPageTests
{
    private const string CallAppPath = @"C:\Apps\Call.exe";
    private const string LongCallApp = "Enterprise Communications and Conferencing Client for International Customer Support";
    private const string LongOutgoing = "Outgoing worldwide customer support with simultaneous interpretation";
    private const string LongIncoming = "Incoming international technical support and escalations in Mandarin";

    [Theory]
    [InlineData(320, 310)]
    [InlineData(374, 142)]
    [InlineData(384, 384)]
    [InlineData(512, 384)]
    [InlineData(678, 384)]
    [InlineData(800, 580)]
    [InlineData(960, 720)]
    [InlineData(1080, 800)]
    [InlineData(1280, 800)]
    public async Task Changing_engine_readiness_keeps_its_name_kind_and_header_geometry(int width, int height)
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        List<PageStep> steps = [];
        void Observe(string label, string kind, bool ready)
        {
            rig.Settle();
            Assert.Equal(ready, (bool)rig.View["engine"]!["ready"]!);
            steps.AddRange([Deliver(rig.View.ToJsonString()), TextInView("engine-name"), TextInView("engine-kind"),
                Inspect(new { label, kind, ready })]);
        }

        Observe("Local engine", "Local", false);
        rig.Local.SetReady(true);
        Observe("Local engine", "Local", true);
        rig.Local.SetReady(false);
        rig.Gemini.SetReady(true);
        using var preparation = rig.Gemini.HoldPreparation();
        rig.PageChoosesEngine(EngineName.Gemini, 1);
        await preparation.Entered.WaitAsync(EventWait.Limit);
        rig.WaitForView(view => (string?)view["engine"]!["savedName"] == "gemini");
        Observe("Local engine", "Local", false);
        preparation.Finish();
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        Observe("Gemini", "Cloud", true);
        rig.Gemini.SetReady(false);
        Observe("Gemini", "Cloud", false);
        RunInFrame(width, height, [.. steps], """
            let geometry;
            function inspectPage({label, kind, ready}) {
              const chip = document.getElementById('engine-chip');
              const mark = chip.querySelector('#engine-readiness');
              const status = document.querySelector('.status').getBoundingClientRect();
              const rect = chip.getBoundingClientRect();
              const position = [status.x, status.y, status.width, status.height, rect.x, rect.y, rect.width, rect.height].join(',');
              if (geometry && geometry !== position) throw Error('Header moved from ' + geometry + ' to ' + position);
              geometry = position;
              if (chip.querySelector('#engine-name').textContent !== label || chip.querySelector('#engine-kind').textContent !== kind)
                throw Error('Engine name or kind changed: ' + chip.innerText);
              if (Boolean(mark.getClientRects().length) !== !ready || (!ready && mark.innerText !== 'Not ready'))
                throw Error('Wrong engine readiness: ' + chip.innerText);
              // On one line beside the name and kind, a cause the chip cannot hold is cut with a sign and whole on hover.
              if (!ready && mark.scrollWidth > mark.clientWidth + 1
                && (getComputedStyle(mark).textOverflow !== 'ellipsis' || !chip.title.includes(mark.textContent)))
                throw Error('The readiness is cut without its whole words: ' + chip.title);
            }
            """);
    }

    private static readonly string[] Navigation =
    [
        "nav-profiles", "nav-engines", "nav-audio-devices", "nav-outgoing", "nav-incoming",
        "nav-hotkeys", "nav-voices", "nav-general", "nav-session",
    ];

    public static TheoryData<int, int, ThemeChoice> HeaderViewports()
    {
        TheoryData<int, int, ThemeChoice> cases = new();
        foreach (var (width, height) in new[] { (800, 580), (960, 720), (1040, 800), (1080, 800), (1181, 720), (1280, 800) })
        {
            cases.Add(width, height, ThemeChoice.Dark);
            cases.Add(width, height, ThemeChoice.Light);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(HeaderViewports))]
    public void Live_states_keep_the_header_in_place_and_its_warnings_readable(int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.Gemini.SetReady(true);
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        Assert.True(rig.Settings.ChooseCallApp(new CallAppChoice(CallAppPath, "Call", "Example")).IsSaved);
        var call = rig.Edge.AddProcess(100, 0, 200, CallAppPath, "Call", "Example");
        var outgoing = rig.Settings.CreateProfile(LongOutgoing, Language.Japanese, Language.English, "");
        var incoming = rig.Settings.CreateProfile(LongIncoming, Language.MandarinChinese, Language.English, "");
        Assert.True(outgoing.IsSaved && incoming.IsSaved, "Could not create the long-name test profiles.");
        var shared = rig.Settings.Current.Profiles.Single(profile => profile.Id == rig.Settings.Current.SelectedProfileId).Name;
        rig.PageLoaded();

        var themeName = theme == ThemeChoice.Dark ? "dark" : "light";
        List<PageStep> steps = [];
        void Observe(string name, string mode, bool incomingOn = false, bool listening = false, bool ownVoice = false,
            string engine = "Local", string? profile = null, bool separate = false, bool missing = false, string? navigation = null, bool starting = false, JsonObject? view = null)
        {
            rig.Settle();
            steps.Add(Deliver((view ?? rig.View).ToJsonString()));
            steps.Add(NoHorizontalOverflow());
            steps.Add(ControlsFit(".status", ".seg, .chip"));
            steps.Add(Inspect(new HeaderExpectation(name, themeName, mode, incomingOn, listening, ownVoice, engine,
                profile ?? shared, LongIncoming, separate, missing ? LongCallApp : null, navigation, starting)));
        }

        Observe("startup with listening enabled", "off");
        Assert.True((bool)rig.PageAsks("pass-through", 1)["accepted"]!, "Pass-through did not start.");
        Observe("pass-through unlocks listening", "pass-through", listening: true, ownVoice: true);
        using (var preparation = rig.Local.HoldPreparation())
        {
            Assert.True((bool)rig.PageAsksIncoming("on", 2)["accepted"]!);
            rig.WaitForView(view => (bool)view["incoming"]!["pending"]!);
            Observe("incoming starting", "pass-through", listening: (bool)rig.View["incoming"]!["listeningActive"]!,
                ownVoice: true, starting: true);
            preparation.Finish();
        }
        rig.WaitForView(view => (bool)view["incoming"]!["on"]!);
        Observe("incoming takes over from listening", "pass-through", incomingOn: true, ownVoice: true);

        var longCall = rig.Edge.AddProcess(101, 0, 201, @"C:\Apps\Conference.exe", LongCallApp, "Example");
        Assert.True(rig.Settings.ChooseCallApp(new CallAppChoice(@"C:\Apps\Conference.exe", LongCallApp, "Example")).IsSaved);
        Observe("long call app", "pass-through", incomingOn: true, ownVoice: true);
        Assert.True((bool)rig.PageAsks("translating", 3)["accepted"]!, "Translating did not start.");
        Observe("translating with original volume silent", "translating", incomingOn: true);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.004).IsSaved);
        Observe("translating with original volume above silent", "translating", incomingOn: true, ownVoice: true);

        rig.PageChoosesEngine(EngineName.Gemini, 4);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        Observe("live engine switched to cloud", "translating", incomingOn: true, ownVoice: true, engine: "Cloud");
        Assert.True(rig.Settings.SelectProfile(outgoing.ProfileId!).IsSaved);
        Observe("long shared profile", "translating", incomingOn: true, ownVoice: true, engine: "Cloud", profile: LongOutgoing);
        Assert.True(rig.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        rig.Settle();
        var muted = rig.View;
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.004).IsSaved);
        foreach (var nav in Navigation)
        {
            steps.Add(Click(nav));
            Observe("silent original on " + nav, "translating", incomingOn: true, engine: "Cloud",
                profile: LongOutgoing, separate: true, navigation: nav, view: muted);
            Observe("separate profiles on " + nav, "translating", incomingOn: true, ownVoice: true,
                engine: "Cloud", profile: LongOutgoing, separate: true, navigation: nav);
        }

        Assert.True(rig.Settings.SelectIncomingProfile(null).IsSaved);
        Observe("returned to shared profile", "translating", incomingOn: true, ownVoice: true, engine: "Cloud", profile: LongOutgoing);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        Observe("original volume returned to silent", "translating", incomingOn: true, engine: "Cloud", profile: LongOutgoing);
        Assert.True((bool)rig.PageAsksIncoming("off", 5)["accepted"]!, "Incoming did not switch off.");
        Assert.True((bool)rig.PageAsks("off", 6)["accepted"]!, "Outgoing did not switch off.");
        Observe("listening with both directions off", "off", listening: true, engine: "Cloud", profile: LongOutgoing);
        rig.Edge.RemoveProcess(longCall);
        rig.Edge.RemoveProcess(call);
        foreach (var nav in Navigation)
        {
            steps.Add(Click(nav));
            Observe("call app lost on " + nav, "off", engine: "Cloud", profile: LongOutgoing, missing: true, navigation: nav);
        }

        Assert.True(rig.Settings.DeleteProfile(outgoing.ProfileId!).IsSaved);
        Observe("selected profile deleted", "off", engine: "Cloud", profile: "No profile selected", missing: true);

        RunAtCssViewport(width, height, [.. steps], ProfileNameStartsScript + HeaderInspection);
    }

    [Theory]
    [MemberData(nameof(HeaderViewports))]
    public void Live_chips_can_open_their_menus_and_select_entries_from_other_views(int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        var next = rig.Settings.CreateProfile(LongOutgoing, Language.Japanese, Language.English, "");
        var separate = rig.Settings.CreateProfile(LongIncoming, Language.MandarinChinese, Language.English, "");
        Assert.True(next.IsSaved && separate.IsSaved, "Could not create the long-name test profiles.");
        Assert.True(rig.Settings.SelectIncomingProfile(separate.ProfileId!).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, "synthetic-gemini-key"));
        Assert.True((bool)rig.PageAsks("translating", 1)["accepted"]!, "Translating did not start before opening the menus.");
        rig.Settle();

        var page = RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver),
            Click("nav-engines"),
            ControlsFit(".status", ".seg, .chip"),
            PointerClick("#engine-chip"),
            WithinViewport("engine-menu"),
            ControlsFit("#engine-menu", "#engine-menu-gemini"),
            PointerClick("#engine-menu-gemini"),
            Click("nav-general"),
            ControlsFit(".status", ".seg, .chip"),
            PressKey("profile-chip", "Enter"),
            WithinViewport("profile-menu"),
            ControlsFit("#profile-menu", "#profile-menu-item-1"),
            PressKey("profile-menu-item-1", "Enter")]);

        var intents = page.Posted.Select(post => JsonNode.Parse(post)!).Where(post => (string?)post["type"] == "intent").ToList();
        Assert.True(intents.Any(post => (string?)post["name"] == "choose-engine" && (string?)post["arguments"]?["engine"] == "gemini"),
            "Clicking the Engine chip and the ready Gemini menu item did not post a Gemini selection.");
        Assert.True(intents.Any(post => (string?)post["name"] == "select-outgoing-profile" && (string?)post["arguments"]?["id"] == next.ProfileId),
            "Pressing Enter on the Profile chip and the long-name menu item did not post that profile's selection.");
    }

    [Theory]
    [InlineData(384, 384)]
    [InlineData(512, 384)]
    [InlineData(620, 580)]
    [InlineData(678, 580)]
    public void A_monitor_clamped_below_the_window_minimum_keeps_the_header_readable(int width, int height)
    {
        // The rail's first five items, beside the menus; the rail below them scrolls in so short a frame.
        const string RailTop = ".rail > .nav-item, #nav-outgoing";
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.Edge.AddProcess(100, 0, 200, CallAppPath, LongCallApp, "Example");
        Assert.True(rig.Settings.ChooseCallApp(new CallAppChoice(CallAppPath, LongCallApp, "Example")).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("pass-through")["accepted"]!);

        var separate = rig.Settings.CreateProfile(LongIncoming, Language.MandarinChinese, Language.English, "");
        Assert.True(separate.IsSaved && rig.Settings.SelectIncomingProfile(separate.ProfileId!).IsSaved);
        rig.Settle();

        RunInFrame(width, height, [.. rig.Sent.Select(Deliver), NoHorizontalOverflow(),
            ControlsFit(".status", ".seg, .chip"), TextInView("listening-indicator"),
            TextInView("outgoing-now"), TextInView("engine-name"), TextInView("engine-kind"),
            Inspect(true)], ProfileNameStartsScript + """
            function inspectPage() {
              const problem = profileNameStartsProblem();
              if (problem) throw Error(problem);
            }
            """);
        if (width <= 512)
        {
            RunInFrame(width, height, [.. rig.Sent.Select(Deliver), Click("engine-chip"),
                WithinViewport("engine-menu"), ControlsFit(".rail", RailTop), Click("profile-chip"),
                WithinViewport("profile-menu"), ControlsFit(".rail", RailTop)]);
        }
    }

    [Fact]
    public void Matching_Windows_rethemes_the_live_warning_in_place()
    {
        using var rig = new AppRig(beforeStart: app => app.ColourMode.StartIn(isDark: true));
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 1)["accepted"]!, "Translating did not start before the Windows theme switch.");
        rig.Settle();
        var dark = rig.View.ToJsonString();
        rig.ColourMode.Report(isDark: false);
        rig.Settle();
        const string darkWarning = "html[data-theme=dark] #outgoing-now";
        const string lightWarning = "html[data-theme=light] #outgoing-now";
        var page = RunAtCssViewport(800, 580,
            Deliver(dark),
            Click("nav-general"),
            ReadStyle(darkWarning, "color"),
            WithinViewport("outgoing-now"),
            Deliver(rig.View.ToJsonString()),
            ReadStyle(lightWarning, "color"),
            WithinViewport("outgoing-now"));

        Assert.NotEqual(page.Styles[darkWarning + " color"], page.Styles[lightWarning + " color"]);
        Assert.Matches("(?i)own voice|your voice", page.TextOf("outgoing-now"));
        Assert.True(page.IsShown("general-view"), "The Windows theme change left the current Settings tab.");
    }

    private sealed record HeaderExpectation(string Name, string Theme, string Mode, bool IncomingOn, bool Listening,
        bool OwnVoice, string Engine, string Profile, string IncomingProfile, bool Separate, string? MissingApp, string? Navigation, bool Starting);

    // Geometry and hit testing run in Edge, in the harness's scratch copy of the shipped page.
    private const string HeaderInspection = """
        let baseline;
        const viewTops = new Map();

        function wordVisible(element, word) {
          const start = element.textContent.indexOf(word);
          if (start < 0) return false;
          const range = document.createRange();
          range.setStart(element.firstChild, start);
          range.setEnd(element.firstChild, start + word.length);
          const box = range.getBoundingClientRect();
          return [box.left + 0.5, box.right - 0.5].every(x =>
            element.contains(document.elementFromPoint(x, box.top + box.height / 2)));
        }

        function inspectPage(expected) {
          const check = (ok, rule, details = '') => {
            if (!ok) throw new Error(expected.Name + ': ' + rule + ' ' + details);
          };
          const read = id => document.getElementById(id);
          const header = document.querySelector('header.status');
          const selectors = ['.mode', '.incoming-mode', '#engine-chip', '#profile-chip'];
          const boxes = selectors.map(selector => header.querySelector(selector).getBoundingClientRect());
          const compact = box => [box.x, box.y, box.width, box.height];
          const sameRow = (first, second) => Math.min(first.bottom, second.bottom) > Math.max(first.top, second.top);
          const [outgoing, incoming, engine, profile] = boxes;
          // "Below 1080 px the chips drop their caption lines and join the switches on one row."
          const arranged = sameRow(outgoing, incoming) && sameRow(incoming, engine) && sameRow(engine, profile)
            && outgoing.left < incoming.left && incoming.left < engine.left && engine.left < profile.left;
          check(arranged, 'expected one row',
            selectors.map((selector, i) => selector + '=[' + compact(boxes[i]) + ']').join(', '));
          const coordinates = [header.getBoundingClientRect(), ...boxes,
            ...Array.from(header.querySelectorAll('.status-group'), group => group.getBoundingClientRect())].map(compact);
          baseline ??= coordinates;
          for (const [i, label] of ['header', ...selectors, 'Outgoing', 'Incoming', 'Engine', 'Profile'].entries()) {
            // The Profile chip sizes to its names (208 to 400 px where the window allows), so only its width may change.
            check(coordinates[i].every((n, j) => n === baseline[i][j] || (label === '#profile-chip' && j === 2)),
              label + ' moved or resized from startup', '[' + baseline[i] + '] -> [' + coordinates[i] + ']');
          }
          check(profile.right <= header.getBoundingClientRect().right && profile.width <= 400, 'Profile chip past the header or wider than 400px', compact(profile));
          if (!expected.MissingApp) {
            const view = expected.Navigation ?? 'nav-session';
            const top = read('view-main').getBoundingClientRect().top;
            if (!viewTops.has(view)) viewTops.set(view, top);
            check(viewTops.get(view) === top, view + ' content moved vertically', viewTops.get(view) + ' -> ' + top);
          }

          const pressed = name => [...header.querySelectorAll('[data-' + name + '][aria-pressed="true"]')]
            .map(button => button.dataset[name]).join(', ');
          if (expected.Navigation) {
            const nav = read(expected.Navigation);
            check(nav.getAttribute('aria-current') === 'page' && read(nav.getAttribute('aria-controls')).getClientRects().length > 0,
              'Expected view did not open', expected.Navigation);
          }
          check(pressed('mode') === expected.Mode, 'G6 outgoing selection', 'expected ' + expected.Mode + ', saw ' + pressed('mode'));
          check(pressed('incoming') === (expected.IncomingOn ? 'on' : 'off'), 'G13 incoming selection', 'saw ' + pressed('incoming'));
          const outgoingWords = read('outgoing-now');
          const modeWords = expected.Mode === 'off' ? /nothing|silent|off/i
            : expected.OwnVoice ? /own voice|your voice/i : /translat/i;
          check(modeWords.test(outgoingWords.textContent), 'G6 outgoing phrase does not name the current mode', outgoingWords.textContent);
          const incomingWords = read('incoming-now').textContent;
          const incomingPattern = expected.Starting ? /starting/i : expected.IncomingOn ? /translat/i : /unchanged|as it is|off|not running/i;
          check(incomingPattern.test(incomingWords), 'G13 incoming phrase does not describe the current mode', incomingWords);
          const stateWord = expected.MissingApp ? 'not running' : expected.Starting ? 'starting' : expected.IncomingOn ? 'translating' : '';
          if (stateWord) check(wordVisible(read('incoming-now'), stateWord), 'incoming state clipped', incomingWords);
          // The chip shows each profile's name by direction; the pairs give way to them ("the chip truncates the incoming name away").
          if (expected.Separate) check(!profileNameStartsProblem(), 'separate profile names cut away', profileNameStartsProblem());
          const listening = read('listening-indicator');
          check(expected.Listening ? /listening/i.test(listening.textContent) && window.standInTextVisible(listening)
                                  : listening.getClientRects().length === 0,
            'G25 listening indicator is hidden, clipped, or present in the wrong state');
          if (expected.MissingApp) {
            const warning = read('listening-missing-items');
            check(warning.textContent.includes(expected.MissingApp) &&
              window.standInTextVisible(warning.querySelector('li')),
              'G25 listening warning naming the lost call app is missing or clipped');
          }

          const color = document.createElement('canvas').getContext('2d');
          color.fillStyle = getComputedStyle(document.documentElement).getPropertyValue('--amber').trim();
          const amber = color.fillStyle;
          color.fillStyle = getComputedStyle(outgoingWords).color;
          check((color.fillStyle === amber) === expected.OwnVoice,
            'G26 outgoing phrase amber in the wrong state', 'computed ' + color.fillStyle + ', amber ' + amber);
          const ownWords = /(?:your own voice|your voice)/i;
          check(ownWords.test(outgoingWords.textContent) === expected.OwnVoice, 'G26 outgoing phrase misstates own voice', outgoingWords.textContent);
          if (expected.OwnVoice) {
            check(window.standInTextVisible(outgoingWords) && outgoingWords.scrollWidth <= outgoingWords.clientWidth, 'G26 own-voice words are clipped', outgoingWords.textContent);
          }
          check(!read('own-voice') && ![...document.querySelectorAll('main > .banner')].some(banner => ownWords.test(banner.textContent)),
            'separate own-voice banner still exists');

          const engineName = read('engine-name');
          const engineKind = read('engine-kind');
          const expectedName = expected.Engine === 'Local' ? 'Local engine' : 'Gemini';
          check(engineName.textContent === expectedName && engineKind.textContent === expected.Engine
            && window.standInTextVisible(engineName) && window.standInTextVisible(engineKind),
            'G1 selected engine name or kind is wrong or clipped', engineName.textContent + ' / ' + engineKind.textContent);
          const profileText = read('profile-chip').textContent;
          check(profileText.includes(expected.Profile) && profileText.includes(expected.IncomingProfile) === expected.Separate,
            'G16 header represents the wrong shared or separate profiles', profileText);
          check(getComputedStyle(document.documentElement).colorScheme === expected.Theme,
            'G32 header rendered under the wrong theme', getComputedStyle(document.documentElement).colorScheme);
        }
        """;
}
