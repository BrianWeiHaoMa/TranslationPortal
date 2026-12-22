using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class SessionSideCardsPageTests
{
    private const string SessionVolume = "session-incoming-voice-volume";
    private const string SettingsVolume = "incoming-voice-volume";
    private const string SettingsSlider = "slider-incoming-voice-volume";
    private const string VolumeIntent = "set-incoming-voice-volume";
    private const string LongKey = "Ctrl + Alt + Shift + Win + Launch Application 2";

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Live_status_keeps_the_controls_in_place_and_text_and_meter_readable(int width, int height)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.PageLoaded();
        List<PageStep> steps = [.. rig.Sent.Select(Deliver), Inspect(new { state = "prerequisites missing" })];
        var hotkeys = rig.Sent.Select(message => JsonNode.Parse(message)).Last(message => (string?)message?["type"] == "hotkeys")!;
        hotkeys["rows"]!.AsArray().Single(row => (string?)row?["hotkey"] == "push-to-talk")!["words"] = "Ctrl + Alt + Shift + Win + F12";
        steps.Add(Deliver(hotkeys.ToJsonString()));

        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var callApp = new CallAppChoice(@"C:\Apps\Studio\Call.exe", "StudioSupportInternationalConferenceAndLiveInterpretationConsole", "Studio");
        rig.Edge.AddProcess(100, 0, 200, callApp.Path, callApp.ProductName, callApp.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(callApp).IsSaved);
        rig.Settle();

        // Drive the browser with whole view messages. Pending states and meter readings have distinct messages.
        var ready = rig.View;
        var revision = (long)ready["microphoneMeter"]!["revision"]!;
        void Observe(string state, string outgoing = "off", string incoming = "off", string style = "push-to-talk",
            bool test = false, bool capturing = false, string? nextStyle = null, string appState = "present", bool paused = false,
            bool ownVoice = false)
        {
            var view = ready.DeepClone();
            view["outgoing"]!["mode"] = outgoing;
            view["outgoing"]!["carriesOwnVoice"] = outgoing == "pass-through" || ownVoice;
            view["outgoing"]!["speechDetectionFailure"] = paused ? "Speech detection failed." : null;
            view["headphoneTest"]!["active"] = test;
            view["headphoneTest"]!["awaitingHold"] = test && !capturing;
            view["outgoingSettings"]!["captureStyle"] = nextStyle ?? style;
            view["outgoingSettings"]!["effectiveCaptureStyle"] = style;
            view["incoming"]!["on"] = incoming == "on";
            view["incoming"]!["pending"] = incoming == "starting";
            view["incoming"]!["listeningActive"] = incoming == "listening";
            view["incoming"]!["listeningPending"] = incoming == "starting listening";
            view["incoming"]!["settings"]!["listening"] = incoming != "off";
            view["incoming"]!["callApp"]!["state"] = appState;
            view["microphoneMeter"]!["revision"] = ++revision;
            view["microphoneMeter"]!["sessionRevision"] = revision;
            view["microphoneMeter"]!["capturing"] = capturing;
            steps.Add(Deliver(view.ToJsonString()));
            if (capturing)
            {
                steps.Add(Deliver(new JsonObject { ["type"] = WindowMessages.MicrophoneLevelType, ["revision"] = revision, ["peak"] = 0.6 }.ToJsonString()));
            }

            steps.Add(Inspect(new { state, capturing, appState }));
        }

        foreach (var mode in new[] { "off", "pass-through", "translating" })
        {
            foreach (var incoming in new[] { "off", "waiting to listen", "starting listening", "listening", "starting", "on" })
            {
                Observe($"{mode}, incoming {incoming}", mode, incoming);
            }
        }

        Observe("chosen app not running", appState: "not-running");
        Observe("the call app launched TranslationPortal", appState: "started-translation-portal");
        Observe("test ready for a hold", test: true);
        Observe("test capturing", test: true, capturing: true);
        Observe("test ended");
        Observe("open mic ready", "translating", style: "open-mic");
        Observe("open mic with own voice", "translating", style: "open-mic", ownVoice: true);
        Observe("open mic paused", "translating", style: "open-mic", paused: true);
        Observe("waiting for a pause", "translating", style: "open-mic", capturing: true);
        Observe("open mic finishing", "translating", style: "open-mic", capturing: true, nextStyle: "push-to-talk");
        Observe("push-to-talk idle", "translating");
        Observe("push-to-talk with own voice", "translating", ownVoice: true);
        Observe("push-to-talk held", "translating", incoming: "on", capturing: true);
        Observe("push-to-talk finishing", "translating", capturing: true, nextStyle: "open-mic");
        steps.Add(Click("nav-incoming"));
        steps.Add(Inspect(new { state = "Settings during capture", sticky = true }));
        steps.Add(Click("nav-session"));
        steps.Add(Inspect(new { state = "Session after visiting Settings", capturing = true }));
        Observe("capture ended", "translating", style: "open-mic");

        steps.AddRange([Click("incoming-summary-call-app"), Click("nav-incoming")]);
        var shortName = new CallAppChoice(@"C:\Apps\Meet.exe", "Meet", "Meet");
        rig.Edge.AddProcess(101, 0, 201, shortName.Path, shortName.ProductName, shortName.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(shortName).IsSaved);
        rig.Settle();
        steps.AddRange([Deliver(rig.View.ToJsonString()), Click("nav-session")]);
        var page = RunAtCssViewport(width, height, [.. steps], StatusInspection);
        Assert.Equal("Meet", page.TextOf("incoming-summary-call-app-name"));
        Assert.False(page.IsDisabled("incoming-summary-call-app"));
    }

    [Fact]
    public void Scrolling_the_Session_cards_keeps_the_live_meter_visible_and_returns_it_to_Outgoing()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent().Sound = _ => 0.65f;
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.False((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(150));
        RunAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Inspect(true)], """
            function inspectPage() {
              const side = document.querySelector('.side');
              const meter = document.getElementById('session-microphone-level');
              function scrollAndCheck(scroll, slot) {
                side.scrollTop = scroll;
                if (scroll && !side.scrollTop) throw new Error('Session side cards did not overflow');
                side.dispatchEvent(new Event('scroll'));
                const box = meter.getBoundingClientRect();
                const hit = document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2);
                if (meter.value <= 0 || !meter.closest(slot) || hit !== meter) {
                  throw new Error('Live microphone meter is missing from ' + slot);
                }
              }
              scrollAndCheck(side.scrollHeight, '.view > #session-microphone-reading');
              scrollAndCheck(0, '#session-speak-meter');
            }
            """);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Dragging_on_Session_while_a_typed_Incoming_save_is_held_shares_the_latest_request(bool accepted)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetIncomingVoiceVolume(0.83).IsSaved);
        app.PageLoaded();

        PageStep[] typed = [Show(app), Click("nav-incoming"), FocusId(SettingsVolume), TypeIn(SettingsVolume, "52.5"),
            CommitValue(SettingsVolume), Click("nav-session")];
        PageStep[] drag = [.. typed, FocusId(SessionVolume), TypeIn(SessionVolume, "0")];
        var preview = Run(drag);
        var request = Assert.Single(Intents(preview));
        AssertVolumeRequest(request, "0.525");
        Assert.Equal("1", preview.FieldValues[SessionVolume]);
        Assert.Equal("1%", preview.TextOf(SessionVolume + "-value"));
        Assert.Equal(0.83, app.Settings.Current.IncomingVoiceVolume);

        // Let the earlier write's view arrive mid-drag, with its answer still held by the page stand-in.
        var before = app.Sent.Count;
        app.PageSays(request);
        var firstView = Show(app);
        var firstAnswer = Deliver(Assert.Single(app.Sent.Skip(before),
            message => (string?)JsonNode.Parse(message)?["type"] == WindowMessages.AnswerType));
        PageStep[] dragging = [.. drag, firstView, ReadStyle("#" + SessionVolume, "--v")];
        var during = Run(dragging);
        Assert.Equal("1", during.FieldValues[SessionVolume]);
        Assert.Equal("1%", during.TextOf(SessionVolume + "-value"));
        Assert.Equal("0%", during.Styles["#" + SessionVolume + " --v"]);

        PageStep[] committed = [.. dragging, CommitValue(SessionVolume), Click("nav-incoming")];
        var pending = Run(committed);
        var requests = Intents(pending).ToArray();
        Assert.Equal(2, requests.Length);
        AssertVolumeRequest(requests[1], "0.01");
        Assert.Equal("52.5", pending.FieldValues[SessionVolume]);
        Assert.Equal("52.5", pending.FieldValues[SettingsVolume]);
        Assert.Equal("52.5", pending.FieldValues[SettingsSlider]);

        // An identical typed request joins the pending Session save and gets its verdict.
        PageStep[] joined = [.. committed, FocusId(SettingsVolume), TypeIn(SettingsVolume, "1"), CommitValue(SettingsVolume, enter: true), firstAnswer];
        var awaiting = Run(joined);
        Assert.Equal(requests, Intents(awaiting));
        Assert.Equal("1", awaiting.FieldValues[SettingsVolume]);
        before = app.Sent.Count;
        using (accepted ? null : app.DenyCreatingSettingsFiles())
        {
            app.PageSays(requests[1]);
        }

        var settled = Run([.. joined, .. app.Sent.Skip(before).Select(Deliver)]);
        var value = accepted ? "1" : "52.5";
        Assert.Equal(accepted, settled.IsHidden("save-feedback"));
        Assert.Equal(accepted ? 0.01 : 0.525, app.Settings.Current.IncomingVoiceVolume);
        Assert.Equal(value, settled.FieldValues[SessionVolume]);
        Assert.Equal(value + "%", settled.TextOf(SessionVolume + "-value"));
        Assert.Equal(value, settled.FieldValues[SettingsVolume]);
        Assert.Equal(value, settled.FieldValues[SettingsSlider]);
    }

    [Fact]
    public void Releasing_a_drag_back_at_its_start_supersedes_a_Settings_save_even_without_change()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetIncomingVoiceVolume(0.01).IsSaved);
        app.PageLoaded();
        var start = Show(app);
        PageStep[] settings = [start, Click("nav-incoming"), FocusId(SettingsVolume),
            TypeIn(SettingsVolume, "70"), CommitValue(SettingsVolume), Click("nav-session")];
        var first = Assert.Single(Intents(Run(settings)));
        app.PageSays(first);
        var released = RunAtCssViewport(800, 580, [.. settings, TypeIn(SessionVolume, "50"), Show(app),
            TypeIn(SessionVolume, "1"), Inspect(SessionVolume)], """
            function inspectPage(id) {
              document.getElementById(id).dispatchEvent(new PointerEvent('pointerup', { bubbles: true }));
            }
            """);
        var last = Assert.Single(Intents(released).Skip(1));
        AssertVolumeRequest(last, "0.01");
        app.PageSays(last);
        Assert.Equal(0.01, app.Settings.Current.IncomingVoiceVolume);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Consecutive_keyboard_steps_start_at_the_latest_requested_volume(bool inSettings)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetIncomingVoiceVolume(0.5).IsSaved);
        app.PageLoaded();
        var slider = inSettings ? SettingsSlider : SessionVolume;
        List<PageStep> steps = [Show(app), ChangeValue(SessionVolume, "51")];
        if (inSettings) steps.Add(Click("nav-incoming"));
        steps.Add(FocusId(slider));
        steps.Add(Inspect(slider));
        var page = RunAtCssViewport(800, 580, [.. steps], """
            function inspectPage(id) {
              const slider = document.getElementById(id);
              for (let i = 0; i < 3; i++) {
                const key = { key: 'ArrowRight', bubbles: true, cancelable: true };
                if (slider.dispatchEvent(new KeyboardEvent('keydown', key))) {
                  // Untrusted key events do not perform Edge's native range increment.
                  slider.value = slider.valueAsNumber + 1;
                  slider.dispatchEvent(new Event('input', { bubbles: true }));
                  slider.dispatchEvent(new Event('change', { bubbles: true }));
                }
                slider.dispatchEvent(new KeyboardEvent('keyup', key));
              }
            }
            """);
        var requests = Intents(page).ToArray();
        Assert.Collection(requests, first => AssertVolumeRequest(first, "0.51"),
            second => AssertVolumeRequest(second, "0.52"), third => AssertVolumeRequest(third, "0.53"),
            fourth => AssertVolumeRequest(fourth, "0.54"));
        foreach (var request in requests) app.PageSays(request);
        Assert.Equal(0.54, app.Settings.Current.IncomingVoiceVolume);
    }

    [Fact]
    public void A_fractional_Settings_volume_fits_the_Session_readout_without_moving_the_slider()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var start = Show(app);
        Assert.True(app.Settings.SetIncomingVoiceVolume(0.52123456789).IsSaved);
        app.Settle();
        var page = RunAtCssViewport(800, 580, [start, Inspect(SessionVolume), Show(app), Inspect(SessionVolume),
            FitsWithoutClipping(".ctl:has(#session-incoming-voice-volume)")], """
            let left;
            function inspectPage(id) {
              const x = document.getElementById(id).getBoundingClientRect().left;
              left ??= x;
              if (x !== left) throw new Error('The fractional readout moved the slider');
              const value = document.getElementById(id + '-value');
              if (value.scrollWidth > value.clientWidth) throw new Error('The readout "' + value.textContent + '" is cut');
            }
            """);
        Assert.Equal("52.1%", page.TextOf(SessionVolume + "-value"));
        Assert.Equal("52.123456789", page.FieldValues[SessionVolume]);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_push_to_talk_key_shows_in_place_outside_translating_and_once_while_translating(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        string KeyWords(string? words) => HotkeysPage.WithWords(rig, "push-to-talk", words);
        var ready = rig.View;
        List<PageStep> steps = [.. rig.Sent.Select(Deliver), .. Enumerable.Range(1, 3).Select(number => Deliver(WindowMessages.Entry(new(
            number, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(900), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English))))];
        void Observe(string state, string mode, string saved, string? key, string? effective = null, bool capturing = false,
            bool test = false, int saidInStatus = 0)
        {
            var view = ready.DeepClone();
            view["outgoing"]!["mode"] = mode;
            view["outgoing"]!["carriesOwnVoice"] = mode == "pass-through";
            view["outgoingSettings"]!["captureStyle"] = saved;
            view["outgoingSettings"]!["effectiveCaptureStyle"] = effective ?? saved;
            view["headphoneTest"]!["active"] = test;
            view["headphoneTest"]!["awaitingHold"] = test && !capturing;
            view["microphoneMeter"]!["capturing"] = capturing;
            steps.Add(Deliver(view.ToJsonString()));
            steps.Add(Inspect(new { state, key, saidInStatus }));
        }

        // The baseline has every reminder as it stays, and no push-to-talk words to show.
        steps.Add(Deliver(KeyWords(null)));
        Observe("off, no push-to-talk words", "off", "push-to-talk", null);
        steps.Add(Deliver(KeyWords(LongKey)));
        // The key shows only where it captures: in off with no test, and in pass-through, it does nothing (G8, G29).
        Observe("off", "off", "push-to-talk", null);
        Observe("pass-through", "pass-through", "push-to-talk", null);
        Observe("a test awaiting a hold", "off", "push-to-talk", LongKey, test: true);
        Observe("translating", "translating", "push-to-talk", null, saidInStatus: 1);
        Observe("capturing", "translating", "push-to-talk", null, capturing: true, saidInStatus: 1);
        Observe("push-to-talk finishing", "translating", "open-mic", null, effective: "push-to-talk", capturing: true);
        Observe("open mic finishing into push-to-talk", "translating", "push-to-talk", null, effective: "open-mic");
        Observe("open mic, off", "off", "open-mic", null);
        Observe("open mic, pass-through", "pass-through", "open-mic", null);
        steps.Add(Deliver(KeyWords("F8")));
        Observe("a test awaiting a hold, short key", "off", "push-to-talk", "F8", test: true);
        RunAtCssViewport(width, height, [.. steps], """
            const longKey = 'Ctrl + Alt + Shift + Win + Launch Application 2';
            let baseline;
            function inspectPage({ state, key, saidInStatus }) {
              if (!document.getElementById('transcript').querySelector('.entry')) throw new Error(state + ': no entries shown');
              const card = document.querySelector('.side-card.out');
              const speak = document.getElementById('session-outgoing-speak');
              const placed = [card, speak, ...card.querySelectorAll('h2 button, .ctl, .ctl input, .ctl button, .keys-line, .side-foot')]
                .map(element => { const box = element.getBoundingClientRect(); return [box.x, box.y, box.width, box.height]; });
              baseline ??= JSON.stringify(placed);
              if (JSON.stringify(placed) !== baseline) throw new Error(state + ': the Outgoing card moved from ' + baseline + ' to ' + JSON.stringify(placed));
              const line = document.getElementById('session-outgoing-push-to-talk');
              if (key === null) {
                if (!line.hidden) throw new Error(state + ': a push-to-talk key shows: ' + line.textContent);
              } else {
                const words = 'Push-to-talk: ' + key;
                if (line.hidden || line.textContent !== words) throw new Error(state + ': the key line says "' + line.textContent + '"');
                if (line.scrollWidth > line.clientWidth + 1 && line.title !== words) throw new Error(state + ': the cut key has no full words');
                const box = line.getBoundingClientRect();
                const bounds = speak.getBoundingClientRect();
                if (box.height === 0 || box.top < bounds.top || box.bottom > bounds.bottom - 1 || box.left < bounds.left || box.right > bounds.right) {
                  throw new Error(state + ': the key line ' + JSON.stringify(box) + ' leaves its status box ' + JSON.stringify(bounds));
                }
                if (document.elementFromPoint(box.left + 2, box.top + box.height / 2) !== line) throw new Error(state + ': the key line is covered');
              }
              // Translating's own words say the key in force; the key line says it only outside translating.
              const said = speak.innerText.split(longKey).length - 1;
              if (said !== saidInStatus + (key === longKey ? 1 : 0)) throw new Error(state + ': the status says the key ' + said + ' times: ' + speak.innerText);
            }
            """);
    }

    [Fact]
    public void Session_names_the_Incoming_direction_as_Settings_does()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var hotkeys = rig.Sent.Select(message => JsonNode.Parse(message)!).Last(message => (string?)message["type"] == "hotkeys");
        foreach (var row in hotkeys["rows"]!.AsArray())
        {
            row!["words"] = "F" + row["hotkey"]!.GetValue<string>().Length;
        }

        RunAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Deliver(hotkeys.ToJsonString()), Inspect(true)], """
            function inspectPage() {
              // Listening is operable directly on Session's Incoming card beside Settings → Incoming so outgoing-only users
              // can discover and enable call-context listening without crossing views (G25).
              const settings = document.querySelector('label[for="listening"]').textContent;
              const session = document.getElementById('session-listening');
              if (!session || settings !== 'Listen while Incoming is off') {
                throw new Error('Listening is missing on Session, or Settings says "' + settings + '"');
              }
              const labels = id => [...document.getElementById(id).children].map(chip => chip.lastChild.textContent).join(', ');
              if (labels('session-incoming-keys') !== 'Incoming') throw new Error('Incoming reminder: ' + labels('session-incoming-keys'));
              if (labels('session-outgoing-keys') !== 'Translate on/off, Off, Cancel') throw new Error('Outgoing reminders: ' + labels('session-outgoing-keys'));
            }
            """);
    }

    [Fact]
    public void Fractional_outgoing_volumes_saved_in_Settings_leave_the_Session_sliders_in_place_and_exact()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.12).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.22).IsSaved);
        // The monitor line shows only while the headphones it plays on are present (G28).
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        List<PageStep> steps = [.. app.Sent.Select(Deliver)];
        void Saved(double ownVoice, double monitor, string ownWords, string monitorWords, string ownExact, string monitorExact)
        {
            Assert.True(app.Settings.SetOutgoingOriginalVolume(ownVoice).IsSaved);
            Assert.True(app.Settings.SetMonitorVolume(monitor).IsSaved);
            app.Settle();
            steps.Add(Show(app));
            steps.Add(Inspect(new { ownWords, monitorWords, ownExact, monitorExact }));
        }

        steps.Add(Inspect(new { ownWords = "12%", monitorWords = "22%", ownExact = "12%", monitorExact = "22%" }));
        Saved(0.123456, 0.223456, "12.3%", "22.3%", "12.3456%", "22.3456%");
        Saved(0.1234567890123456, 0.0123456789012345, "12.3%", "1.2%", "12.34567890123456%", "1.23456789012345%");
        // A value above silent never reads as silent or off, and keeps the own voice's amber mark (G6, G26, G28).
        Saved(0.004, 0.004, "0.4%", "0.4%", "0.4%", "0.4%");
        Saved(0.0000001, 0.0000001, "<0.1%", "<0.1%", "0.00001%", "0.00001%");
        Saved(0, 0, "Off", "Off", "Off", "Off");
        RunAtCssViewport(800, 580, [.. steps], """
            let baseline;
            function inspectPage({ ownWords, monitorWords, ownExact, monitorExact }) {
              const rows = [['session-original-volume', ownWords, ownExact], ['session-monitor-volume', monitorWords, monitorExact]];
              const placed = JSON.stringify(rows.flatMap(([id]) => [id, id + '-value'].map(part => {
                const box = document.getElementById(part).getBoundingClientRect();
                return [box.x, box.y, box.width, box.height];
              })));
              baseline ??= placed;
              if (placed !== baseline) throw new Error('A slider or read-out moved from ' + baseline + ' to ' + placed);
              for (const [id, words, exact] of rows) {
                const slider = document.getElementById(id);
                const value = document.getElementById(id + '-value');
                // A range input keeps fifteen significant digits of its value; the thumb stands there all the same.
                const stands = exact.endsWith('%') ? Number(exact.slice(0, -1)) : 0;
                if (Math.abs(slider.valueAsNumber - stands) > 1e-9) throw new Error('#' + id + ' slider stands at ' + slider.value + '; expected ' + stands);
                if (value.textContent !== words) throw new Error('#' + id + ' reads "' + value.textContent + '"; expected "' + words + '"');
                if (value.scrollWidth > value.clientWidth || !window.standInTextVisible(value)) throw new Error('#' + id + ' read-out is cut');
                if (!window.standInTextVisible(slider.closest('.ctl').querySelector('.name'))) throw new Error('#' + id + ' caption is cut');
                if (value.title !== exact || slider.getAttribute('aria-valuetext') !== exact) {
                  throw new Error('#' + id + ' exact value "' + value.title + '" / "' + slider.getAttribute('aria-valuetext') + '"; expected "' + exact + '"');
                }
              }
              const own = document.getElementById('session-original-volume-value');
              if (own.classList.contains('is-own-voice') !== (ownWords !== 'Off')) throw new Error('The own voice mark is wrong at ' + ownWords);
            }
            """);
    }

    private static void AssertVolumeRequest(string request, string amount)
    {
        var message = JsonNode.Parse(request)!;
        Assert.Equal(VolumeIntent, (string?)message["name"]);
        Assert.Equal(amount, (string?)message["arguments"]!["value"]);
    }

    private const string StatusInspection = """
        const side = document.querySelector('.side');
        const baselines = {};
        let liveForm;
        let captureMeterPosition;

        function inspectPage({ state, capturing = false, sticky = false, appState = 'present' }) {
          const meter = document.getElementById('session-microphone-level');
          if (sticky) {
            checkMeter(state, meter, document.querySelector('.view'), true);
            if (getComputedStyle(meter.parentElement).position !== 'sticky') {
              throw new Error(`${state}: the meter needs to stay in view while scrolling`);
            }
            return;
          }

          const cards = ['session-outgoing-speak', 'session-incoming-speak'].map(id => document.getElementById(id));
          const positions = cards.map(box => {
            const card = box.closest('.side-card');
            const origin = card.getBoundingClientRect();
            // The compact form leaves out the microphone's name, and shows the microphone only while it is missing.
            const foot = side.classList.contains('is-compact') && card.matches('.out') ? '' : ', .side-foot';
            const reminders = [...card.querySelectorAll('.keys-line:not([hidden])')].filter(line => line.getClientRects().length > 0);
            const rows = [box, ...card.querySelectorAll('.ctl, .ctl input, .ctl button' + foot), ...reminders];
            return rows.map(row => {
              const bounds = row.getBoundingClientRect();
              return [bounds.x - origin.x, bounds.y - origin.y, bounds.width, bounds.height];
            });
          });
          // The notice the missing prerequisites raise above the view may change the form; no later state change may.
          const form = side.classList.contains('is-compact') ? 'compact' : 'full';
          if (state !== 'prerequisites missing') {
            liveForm ??= form;
            if (form !== liveForm) throw new Error(`${state}: the side cards changed from the ${liveForm} form to the ${form} form`);
          }
          // A banner above the view drops the compact form's unset key reminders and unheard rows, so states compare
          // with those that share their banner, or its absence, and their unheard row.
          const banner = !document.getElementById('setbacks').hidden;
          const kind = form + (banner ? ' under a banner' + (side.querySelector('.ctl.is-unheard') ? ', a row unheard' : '') : '');
          baselines[kind] ??= positions;
          if (JSON.stringify(positions) !== JSON.stringify(baselines[kind])) {
            throw new Error(`${state}: card-relative position or size shifted from ${JSON.stringify(baselines[kind])} to ${JSON.stringify(positions)}`);
          }

          checkMeter(state, meter, document.getElementById('session-speak-meter'), capturing);
          if (capturing) {
            const status = cards[0].getBoundingClientRect();
            const bounds = meter.getBoundingClientRect();
            const position = `${bounds.x - status.x},${bounds.y - status.y}`;
            captureMeterPosition ??= position;
            if (position !== captureMeterPosition) throw new Error(`${state}: the meter moved inside the status box`);
          }
          for (const id of ['session-outgoing-speak-title', 'capture-style-status', 'incoming-summary-call-app', 'incoming-summary-sound']) {
            const words = document.getElementById(id);
            words.scrollIntoView({ block: 'nearest' });
            if (id === 'incoming-summary-call-app') {
              // The name is a menu cut to its line in the box; the menu, which lists the chosen app, says it whole.
              const name = document.getElementById('incoming-summary-call-app-name');
              const box = words.getBoundingClientRect();
              const bounds = words.closest('.speak').getBoundingClientRect();
              if (box.height === 0 || box.top < bounds.top || box.bottom > bounds.bottom || box.left < bounds.left || box.right > bounds.right + 0.5) {
                throw new Error(`${state}: the call app menu leaves its status box`);
              }
              if (name.scrollWidth > name.clientWidth + 1) {
                words.click();
                const menu = document.getElementById('incoming-call-app-menu');
                const item = [...menu.querySelectorAll('.menu-item-name')].find(each => each.textContent === name.textContent);
                if (menu.hidden || !item || !window.standInTextVisible(item)) throw new Error(`${state}: the complete call app name cannot be read`);
                words.click();
                if (!menu.hidden || words.getAttribute('aria-expanded') !== 'false') throw new Error('Cannot close the call app menu');
              }
            } else if (id === 'incoming-summary-sound' && words.hidden
                && (appState === 'not-running' || document.getElementById('incoming-summary-call-app-name').textContent === 'No call app chosen')) {
              // With no call app chosen, or the chosen one not running, there is no call app sound to speak of.
            } else if (!window.standInTextVisible(words)) {
              const range = document.createRange();
              range.selectNodeContents(words);
              const box = range.getBoundingClientRect();
              const hit = document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2);
              throw new Error(`${state}: text clipped in #${id} (${words.textContent}) at ${JSON.stringify(box)} under ${hit?.outerHTML.slice(0, 100)}`);
            }
          }
          const incoming = document.getElementById('incoming-summary-status');
          if (!incoming.textContent.includes('unchanged')) {
            throw new Error(`${state}: the call app sound disclosure disappeared`);
          }
          side.scrollTop = 0;
        }

        function checkMeter(state, meter, slot, visible) {
          const bounds = meter.getBoundingClientRect();
          if (!visible && bounds.width === 0) return;
          const centre = document.elementFromPoint(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2);
          if (!visible || meter.parentElement.parentElement !== slot || centre !== meter || meter.value !== 0.6) {
            throw new Error(`${state}: the capture meter is missing, misplaced, obstructed, or stale`);
          }
        }
        """;
}
