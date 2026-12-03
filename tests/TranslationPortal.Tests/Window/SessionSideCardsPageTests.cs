using System.Text.Json.Nodes;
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

            steps.Add(Inspect(new { state, capturing }));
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
        Assert.Equal("Meet", page.TextOf("incoming-summary-call-app"));
        Assert.True(page.IsDisabled("incoming-summary-call-app"));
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
            }
            """);
        Assert.Equal("52.1%", page.TextOf(SessionVolume + "-value"));
        Assert.Equal("52.123456789", page.FieldValues[SessionVolume]);
    }

    private static void AssertVolumeRequest(string request, string amount)
    {
        var message = JsonNode.Parse(request)!;
        Assert.Equal(VolumeIntent, (string?)message["name"]);
        Assert.Equal(amount, (string?)message["arguments"]!["value"]);
    }

    private const string StatusInspection = """
        const side = document.querySelector('.side');
        let baseline;
        let captureMeterPosition;

        function inspectPage({ state, capturing = false, sticky = false }) {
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
            const rows = [box, ...card.querySelectorAll('.ctl, .ctl input, .ctl button, .keys-line:not([hidden]), .side-foot')];
            return rows.map(row => {
              const bounds = row.getBoundingClientRect();
              return [bounds.x - origin.x, bounds.y - origin.y, bounds.width, bounds.height];
            });
          });
          baseline ??= positions;
          if (JSON.stringify(positions) !== JSON.stringify(baseline)) {
            throw new Error(`${state}: card-relative position or size shifted from ${JSON.stringify(baseline)} to ${JSON.stringify(positions)}`);
          }

          checkMeter(state, meter, document.getElementById('session-speak-meter'), capturing);
          if (capturing) {
            const status = cards[0].getBoundingClientRect();
            const bounds = meter.getBoundingClientRect();
            const position = `${bounds.x - status.x},${bounds.y - status.y}`;
            captureMeterPosition ??= position;
            if (position !== captureMeterPosition) throw new Error(`${state}: the meter moved inside the status box`);
          }
          for (const id of ['session-outgoing-speak-title', 'capture-style-status', 'incoming-summary-call-app', 'incoming-summary-status']) {
            const words = document.getElementById(id);
            words.scrollIntoView({ block: 'nearest' });
            if (id === 'incoming-summary-call-app') {
              if (words.scrollHeight > words.clientHeight + 1 && getComputedStyle(words).overflowY === 'auto') {
                throw new Error(`${state}: the call app name scrolls inside the Session cards`);
              }
              const truncated = words.scrollWidth > words.clientWidth + 1;
              if (truncated) {
                if (words.disabled || words.getAttribute('aria-expanded') !== 'false') throw new Error('Cannot expand the call app name');
                words.click();
              }
              words.scrollIntoView({ block: 'center' });
              if (!window.standInTextVisible(words)) throw new Error(`${state}: the complete call app name cannot be read`);
              if (truncated) {
                words.click();
                if (words.getAttribute('aria-expanded') !== 'false') throw new Error('Cannot collapse the call app name');
              }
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
