using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Getting through first-run setup (G20, G21, P1): with no VB-CABLE device listed, Session's virtual-microphone line
/// offers VB-CABLE's page in the user's own browser and says what installing it takes; the rail counts the setup lines
/// still unready; and a view opened from the setup list says once its line is ready and leads to the next one or back
/// to Session, following the line rather than the view. Through the composed app and headless Edge.
/// </summary>
public sealed class FirstRunSetupFlowPageTests
{
    private const string CableAddress = "https://vb-audio.com/Cable/";

    [Fact]
    public void With_no_VB_CABLE_listed_Session_opens_its_page_in_the_browser_and_says_what_installing_takes()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var view = JsonNode.Parse(app.View.ToJsonString())!;
        var cable = view["virtualMicrophone"]!.AsObject();
        Assert.False((bool)cable["cableListed"]!);
        Assert.Equal(CableAddress, (string?)cable["address"]);
        // The page opens what the host sent, not an address of its own.
        const string elsewhere = "https://cable.example/get/";
        cable["address"] = elsewhere;
        cable["remedy"] = ((string)cable["remedy"]!).Replace(CableAddress, elsewhere, StringComparison.Ordinal);

        var page = RunInFrame(800, 580, [
            Deliver(view.ToJsonString()),
            Inspect(new { op = "get", address = elsewhere }),
            Click("nav-audio-devices"),
        ], Script);

        var remedy = page.TextOf("audio-virtual-mic-remedy");
        foreach (var words in Needed)
        {
            Assert.Contains(words, remedy, StringComparison.Ordinal);
        }

        Assert.Contains($"<a href=\"{elsewhere}\">{elsewhere}</a>", remedy, StringComparison.Ordinal);
        Assert.Equal("No VB-CABLE was found, so there is no virtual microphone.", page.TextOf("audio-virtual-mic-missing-says"));
    }

    [Fact]
    public void With_VB_CABLE_listed_but_one_device_off_the_line_opens_Audio_and_not_the_website()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.CableRecording!.Remove();
        app.PageLoaded();
        app.WaitForView(view => !(bool)view["virtualMicrophone"]!["present"]!);
        var view = JsonNode.Parse(app.View.ToJsonString())!;
        Assert.True((bool)view["virtualMicrophone"]!["cableListed"]!);
        // Even sent an address, the page offers the website only while no VB-CABLE device is listed at all.
        view["virtualMicrophone"]!["address"] = CableAddress;

        RunInFrame(800, 580, [Deliver(view.ToJsonString()), Inspect(new { op = "audio" })], Script);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_rail_counts_the_unready_setup_lines_until_setup_is_done(int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.PageLoaded();
        app.Settle();
        var fresh = app.View.ToJsonString();
        var microphone = app.MakeEverythingPresent();
        app.Settle();
        var headphonesMissing = app.View.ToJsonString();
        app.MakeHeadphonesPresent();
        app.Edge.AddVirtualCable();
        app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
        var ready = app.View.ToJsonString();
        Assert.NotNull(microphone);

        var testing = JsonNode.Parse(headphonesMissing)!;
        testing["headphoneTest"]!["active"] = true;

        RunInFrame(width, height, [
            Deliver(fresh), Inspect(new { op = "count", left = -1 }),
            Deliver(headphonesMissing), Inspect(new { op = "count", left = 2 }),
            // A finished test entry keeps Session's remaining setup list and rail count alive until setup is done.
            Deliver(TestEntry), Inspect(new { op = "count", left = 2 }),
            // While a headphone test is running, the transcript leads and the count hides.
            Deliver(testing.ToJsonString()), Inspect(new { op = "count", left = 0 }),
        ], Script);
        RunInFrame(width, height, [Deliver(fresh), Deliver(ready), Inspect(new { op = "count", left = 0 })], Script);
    }

    [Fact]
    public void A_view_opened_from_setup_offers_the_private_test_while_only_the_cable_is_left_and_follows_its_line_back_to_Session()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.Settle();
        var devicesMissing = app.View.ToJsonString();
        app.MakeHeadphonesPresent();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        app.Edge.AddVirtualCable();
        app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
        var ready = app.View.ToJsonString();

        RunInFrame(1280, 800, [
            Deliver(devicesMissing),
            Click("setup-devices"),
            Strip("audio-devices-view", null, null, null),
            // The headphone test needs no virtual microphone, so it is offered instead of the cable's step.
            Deliver(cableMissing),
            Strip("audio-devices-view", "Microphone & headphones ready", null, null),
            Inspect(new { op = "try", offered = true }),
            Deliver(ready),
            Strip("audio-devices-view", "Microphone & headphones ready", null, null),
            Inspect(new { op = "try", offered = false }),
            Click("setup-return-session"),
            Strip("session-view", null, null, null),
        ], Script);
    }

    [Fact]
    public void Engines_leads_on_to_Profiles_and_any_rail_visit_ends_the_way_back()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        app.Settle();
        var engineMissing = app.View.ToJsonString();
        app.Local.SetReady(true);
        app.Settle();
        var profileMissing = app.View.ToJsonString();

        RunInFrame(1280, 800, [
            Deliver(engineMissing),
            Click("setup-engine"),
            Strip("engines-view", null, null, null),
            Deliver(profileMissing),
            Strip("engines-view", "Engine ready", "Next: Profile", null),
            // The rail's own item for the view in sight leaves setup too.
            Click("nav-engines"),
            Strip("engines-view", null, null, null),
            Click("nav-session"),
            Deliver(engineMissing),
            Click("setup-engine"),
            Deliver(profileMissing),
            Strip("engines-view", "Engine ready", "Next: Profile", null),
            Click("setup-return-next"),
            Strip("profiles-view", null, null, "#new-profile"),
            // A visit through the rail leaves setup: back on Engines, nothing says the engine is ready.
            Click("nav-engines"),
            Deliver(profileMissing),
            Strip("engines-view", null, null, null),
            // A view reached the ordinary way never shows the strip.
            Click("nav-session"),
            Click("nav-engines"),
            Deliver(engineMissing),
            Deliver(profileMissing),
            Strip("engines-view", null, null, null),
        ], Script);
    }

    [Theory]
    [InlineData("nav-outgoing", "outgoing-view")]
    [InlineData("nav-incoming", "incoming-view")]
    [InlineData("nav-hotkeys", "hotkeys-view")]
    [InlineData("nav-voices", "voices-view")]
    [InlineData("nav-general", "general-view")]
    public void A_press_on_a_Settings_item_in_the_rail_ends_the_way_back(string item, string view)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        app.Settle();
        var engineMissing = app.View.ToJsonString();
        app.Local.SetReady(true);
        app.Settle();
        var profileMissing = app.View.ToJsonString();

        RunInFrame(1280, 800, [
            Deliver(engineMissing),
            Click("setup-engine"),
            Deliver(profileMissing),
            Strip("engines-view", "Engine ready", "Next: Profile", null),
            Click(item),
            Strip(view, null, null, null),
            // Back on Engines by the Engine menu, not the rail, nothing says the engine is ready: setup was left.
            Click("engine-chip"),
            Click("engine-menu-manage"),
            Deliver(profileMissing),
            Strip("engines-view", null, null, null),
        ], Script);
    }

    [Fact]
    public void Next_leads_to_the_cloud_key_when_the_chosen_engine_is_the_cloud_one()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.PageLoaded();
        app.Settle();
        var devicesMissing = app.Sent.Select(Deliver).ToList();
        app.MakeHeadphonesPresent();
        app.Settle();
        Assert.False((bool)app.View["engine"]!["ready"]!);

        RunInFrame(1280, 800, [
            .. devicesMissing,
            Deliver(EngineMessages.CloudKey(EngineName.Gemini, default, false, null)),
            Click("setup-devices"),
            Deliver(app.View.ToJsonString()),
            Strip("audio-devices-view", "Microphone & headphones ready", "Next: Engine", null),
            Click("setup-return-next"),
            Strip("engines-view", null, null, "#gemini-key"),
        ], Script);
    }

    private static void ChooseBothDevices(AppRig app)
    {
        app.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        Assert.True(app.Settings.ChooseMicrophone(new(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
        app.MakeHeadphonesPresent();
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_setup_strip_appears_on_every_route_operates_by_pointer_and_Enter_and_leaves_with_the_view(int width, int height)
    {
        using var app = new AppRig();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        var fresh = app.View.ToJsonString();
        var noKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);
        var checkedKey = EngineMessages.CloudKey(EngineName.Gemini, new(true, true, "wxyz"), false, null);
        ChooseBothDevices(app);
        var devicesReady = app.View.ToJsonString();
        Assert.False((bool)app.PageAsks("translating", 901)["accepted"]!);
        app.Settle();
        var withBanner = app.View.ToJsonString();
        app.Gemini.SetReady(true);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini" && (bool)view["engine"]!["ready"]!);
        var engineReady = app.View.ToJsonString();
        var profileId = app.Settings.CreateProfile("Call", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(profileId).IsSaved);
        app.Settle();
        var allReady = app.View.ToJsonString();

        OperateAtCssViewport(width, height, [Deliver(fresh), Deliver(noKey)], "", page =>
        {
            string StripState() => page.Evaluate<string>(
                "(() => { const s = document.getElementById('setup-return'); if (s.hidden) return 'hidden';"
                + " const n = document.getElementById('setup-return-next');"
                + " return document.getElementById('setup-return-done').textContent + '|' + (n.hidden ? '' : n.textContent); })()");
            string View() => page.Evaluate<string>("document.querySelector('[data-panel]:not([hidden])')?.dataset.panel ?? ''");

            // 1. Rail press into Audio (virtual-microphone already ready -> no premature strip); Enter on Next.
            page.ClickId("nav-audio-devices"); Assert.Equal("hidden", StripState());
            page.Deliver(devicesReady); Assert.Equal("Microphone & headphones ready|Next: Engine", StripState());
            page.Evaluate<bool>("(document.getElementById('setup-return-next').focus(), true)");
            page.KeyWithText("Enter", 13, "\r"); Assert.Equal(("engines-view", "hidden"), (View(), StripState()));

            // 2. Banner's lead from another view, and Go to fix while already on Engines (real pointer clicks).
            void ClickBannerFix(string lack)
            {
                var pt = page.Evaluate<double[]>("(() => { const b = [...document.querySelectorAll('button[data-fix-lack=\"" + lack + "\"]')].find(e => e.getClientRects().length);"
                    + " b.scrollIntoView({ block: 'nearest' }); const r = b.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()");
                page.Move(pt[0], pt[1]); page.Press(pt[0], pt[1]); page.Release(pt[0], pt[1]);
            }
            page.ClickId("nav-voices"); page.Deliver(withBanner); ClickBannerFix("engine-not-ready");
            Assert.Equal(("engines-view", "hidden"), (View(), StripState()));
            page.ClickId("nav-engines"); ClickBannerFix("engine-not-ready");
            page.Deliver(checkedKey); page.Deliver(engineReady);
            Assert.Equal("Engine ready|Next: Profile", StripState());

            // 3. Header Engine chip route into Engines.
            page.ClickId("nav-session");
            page.Deliver(devicesReady);
            page.Deliver(noKey);
            page.ClickId("engine-chip");
            page.ClickId("engine-menu-gemini");
            Assert.Equal(("engines-view", "hidden"), (View(), StripState()));
            page.Deliver(checkedKey);
            page.Deliver(engineReady);
            Assert.Equal("Engine ready|Next: Profile", StripState());

            // 4. Strip's Next into Profiles, held profile draft (tpShell.leaveView), and Enter on Back to Session.
            page.ClickId("setup-return-next");
            Assert.Equal(("profiles-view", "hidden"), (View(), StripState()));
            page.Deliver(allReady);
            Assert.Equal("Profile ready|", StripState());
            page.ClickId("edit-profile-0");
            page.ClickId("profile-context");
            page.TypeText("unsaved draft");
            page.ClickId("setup-return-session");
            Assert.Equal(("profiles-view", "Profile ready|"), (View(), StripState()));
            page.ClickId("keep-profile-draft");
            Assert.Equal("Profile ready|", StripState());
            page.ClickId("setup-return-session");
            page.ClickId("discard-profile-draft");
            Assert.Equal(("session-view", "hidden"), (View(), StripState()));

            page.Deliver(engineReady);
            page.ClickId("nav-profiles");
            page.Deliver(allReady);
            Assert.Equal("Profile ready|", StripState());
            page.Evaluate<bool>("(document.getElementById('setup-return-session').focus(), true)");
            page.KeyWithText("Enter", 13, "\r");
            Assert.Equal(("session-view", "hidden"), (View(), StripState()));

            // 5. Ready user: visiting fixing views never shows the strip.
            foreach (var nav in new[] { "nav-audio-devices", "nav-profiles", "nav-engines" })
            {
                page.ClickId(nav); Assert.Equal("hidden", StripState());
            }
            return true;
        });
    }

    [Fact]
    public void Next_skips_a_running_local_download_and_still_leads_to_Engine_in_every_actionable_state()
    {
        using var app = new AppRig();
        app.Local.SetReady(false);
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.PageLoaded(); app.Settle();
        var fresh = app.View.ToJsonString();
        ChooseBothDevices(app);
        var devicesReadyProfileMissing = app.View.ToJsonString();
        var profileId = app.Settings.CreateProfile("Call", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(profileId).IsSaved); app.Settle();
        var onlyEngineMissing = app.View.ToJsonString();
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var geminiNoKey = app.View.ToJsonString();
        app.Local.SetReady(true); app.Gemini.SetReady(true);
        Assert.True(app.Settings.ChooseEngine(EngineName.Local).IsSaved);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "local" && (bool)view["engine"]!["ready"]!);
        var koreanId = app.Settings.CreateProfile("Seoul", Language.Korean, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(koreanId).IsSaved);
        app.WaitForView(view => view["outgoing"]!["translatingLacks"]!.AsArray().Any(lack => (string?)lack == "engine-language"));
        var languageLacked = app.View.ToJsonString();

        const long total = 5_000_000_000L;
        var downloading = WindowMessages.LocalModels(new LocalModelsState(false, true, total, 2_000_000_000L, null), removing: false);
        var notStarted = WindowMessages.LocalModels(new LocalModelsState(false, false, total, null, null), removing: false, keptBytes: 0);
        var failed = WindowMessages.LocalModels(new LocalModelsState(false, true, total, null, LocalModelDownloadFailure.Network), removing: false, keptBytes: 0);
        var paused = WindowMessages.LocalModels(new LocalModelsState(false, true, total, null, null), removing: false, keptBytes: 1_000_000_000L);
        var localReady = WindowMessages.LocalModels(new LocalModelsState(true, true, total, null, null), removing: false, keptBytes: total);
        var noKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);
        var hasKey = EngineMessages.CloudKey(EngineName.Gemini, new(true, true, "k9k9"), false, null);

        OperateAtCssViewport(800, 580, [Deliver(fresh), Deliver(downloading), Deliver(noKey)], "", page =>
        {
            string NextText() => page.Evaluate<string>("(() => { const n = document.getElementById('setup-return-next'); return n.hidden ? '' : n.textContent; })()");
            string Count() => page.Evaluate<string>("document.getElementById('nav-session-left-count').textContent");
            page.ClickId("setup-devices");
            page.Deliver(devicesReadyProfileMissing);
            Assert.Equal(("Next: Profile", "2"), (NextText(), Count()));
            Assert.False(page.Evaluate<bool>("document.querySelector('#session-readiness li[data-setup-line=\"engine\"]').classList.contains('is-ready')"));
            page.Deliver(onlyEngineMissing);
            Assert.Equal(("", "1"), (NextText(), Count()));
            foreach (var (modelsMsg, viewMsg, keyMsg, expectedFocus) in new[]
            {
                (notStarted, onlyEngineMissing, noKey, "download-local-models"),
                (failed, onlyEngineMissing, noKey, "download-local-models"),
                (paused, onlyEngineMissing, noKey, "download-local-models"),
                (notStarted, geminiNoKey, noKey, "gemini-key"),
                (localReady, languageLacked, hasKey, "select-gemini"),
            })
            {
                page.ClickId("nav-session");
                page.Deliver(fresh);
                page.Deliver(modelsMsg);
                page.Deliver(keyMsg);
                page.ClickId("setup-devices");
                page.Deliver(viewMsg);
                Assert.Equal("Next: Engine", NextText());
                page.ClickId("setup-return-next");
                Assert.Equal(expectedFocus, page.Evaluate<string>("document.activeElement?.id ?? ''"));
            }
            return true;
        });
    }

    // A finished test entry: the transcript is no longer empty.
    private static readonly string TestEntry = WindowMessages.Entry(new(1, 4, Direction.Outgoing, "右に敵", "Enemy on the right",
        UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900), IsTest: true,
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English), false);

    private static readonly string[] Needed = [
        "Install VB-CABLE from",
        "administrator rights",
        "Windows may ask you to restart",
        "turn its devices on in Windows' sound settings",
        "turns ready by itself once both VB-CABLE devices are on",
    ];

    private static PageStep Strip(string view, string? done, string? next, string? focus) =>
        Inspect(new { op = "strip", view, done, next, focus });

    private static readonly string Script = $$"""
        const needed = {{System.Text.Json.JsonSerializer.Serialize(Needed)}};
        function shownView() {
          return document.querySelector('.rail [data-view][aria-current="page"]')?.dataset.view;
        }
        function visible(element) {
          return Boolean(element) && !element.closest('[hidden]') && element.getClientRects().length > 0;
        }
        function inspectPage(expected) {
          const button = document.getElementById('setup-virtual-microphone');
          if (expected.op === 'get') {
            const opened = [];
            const open = window.open;
            const href = location.href;
            window.open = (...args) => { opened.push(args); return null; };
            try {
              if (button.textContent !== 'Get VB-CABLE') throw Error('Expected Get VB-CABLE, not ' + button.textContent);
              const row = button.closest('li');
              for (const words of needed) {
                if (!row.innerText.includes(words)) throw Error('Session line lacks "' + words + '": ' + row.innerText);
              }
              button.click();
            } finally {
              window.open = open;
            }
            if (opened.length !== 1 || opened[0][0] !== expected.address || opened[0][1] !== '_blank') {
              throw Error('Expected one new window at ' + expected.address + ', got ' + JSON.stringify(opened));
            }
            if (location.href !== href || shownView() !== 'session-view') throw Error('The page itself moved');
            if (visible(document.getElementById('setup-return'))) throw Error('Opening the website started setup navigation');
          } else if (expected.op === 'audio') {
            const open = window.open;
            let opened = false;
            window.open = () => { opened = true; return null; };
            try {
              if (button.textContent !== 'Audio') throw Error('Expected Audio, not ' + button.textContent);
              button.click();
            } finally {
              window.open = open;
            }
            if (opened || shownView() !== 'audio-devices-view') throw Error('Expected Audio, opened website: ' + opened);
          } else if (expected.op === 'count') {
            const item = document.getElementById('nav-session');
            const badge = document.getElementById('nav-session-left');
            const unready = document.querySelectorAll('#session-readiness li:not(.is-ready)').length;
            const listShown = visible(document.getElementById('session-readiness'));
            if (expected.left === -1) expected.left = unready;
            if (expected.left === 0) {
              if (visible(badge)) throw Error('Count still shown: ' + badge.innerText);
              return;
            }
            if (!listShown || unready !== expected.left) throw Error('Setup list shows ' + unready + ' unready');
            if (!visible(badge) || !badge.innerText.startsWith(String(expected.left))) throw Error('Count reads ' + badge.innerText);
            const words = badge.getBoundingClientRect();
            const box = item.getBoundingClientRect();
            if (words.left < box.left - 0.5 || words.right > box.right + 0.5 || words.top < box.top - 0.5 || words.bottom > box.bottom + 0.5) {
              throw Error('Count outside its item: ' + JSON.stringify(words) + ' in ' + JSON.stringify(box));
            }
            const wide = innerWidth >= 1080;
            if (wide !== badge.innerText.includes('left')) throw Error('Count words at ' + innerWidth + ': ' + badge.innerText);
            const label = item.querySelector(':scope > span:last-child');
            if (wide && label.getBoundingClientRect().right > words.left + 0.5) throw Error('Count overlaps Session');
            if (document.getElementById('nav-session-left-count').textContent !== String(expected.left)) throw Error('Count text');
            if (!item.getAttribute('aria-describedby')?.includes('nav-session-left')) throw Error('Count not described');
          } else if (expected.op === 'try') {
            if (visible(document.getElementById('setup-return-try')) !== expected.offered) throw Error('Try in headphones offered: ' + !expected.offered);
          } else if (expected.op === 'strip') {
            const strip = document.getElementById('setup-return');
            if (shownView() !== expected.view) throw Error('On ' + shownView() + ', expected ' + expected.view);
            if (!expected.done) {
              if (visible(strip)) throw Error('Strip shown: ' + strip.innerText);
            } else {
              if (!visible(strip)) throw Error('Strip hidden, expected ' + expected.done);
              const text = strip.innerText;
              if (!text.includes(expected.done) || !visible(document.getElementById('setup-return-session'))) throw Error(text);
              const next = document.getElementById('setup-return-next');
              if (expected.next ? !visible(next) || next.textContent !== expected.next : visible(next)) throw Error('Next: ' + text);
              const box = strip.getBoundingClientRect();
              if (box.left < 0 || box.right > innerWidth || box.top < 0) throw Error('Strip outside the window');
            }
            if (expected.focus && document.activeElement !== document.querySelector(expected.focus)) {
              throw Error('Focus on ' + document.activeElement?.outerHTML.slice(0, 80) + ', expected ' + expected.focus);
            }
          }
        }
        """;
}
