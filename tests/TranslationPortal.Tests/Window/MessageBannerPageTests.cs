using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class MessageBannerPageTests
{
    private const string OutgoingNotice = "refusal";
    private const string IncomingNotice = "incoming-refusal";
    private const string ListeningNotice = "listening-missing";
    private const string TestNotice = "headphone-test-refusal";
    private const string KeyNotice = "gemini-key-feedback";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    [Fact]
    public void Dismissing_an_outgoing_refusal_survives_an_unrelated_update_but_not_the_same_refusal_again()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.Settle();
        var steps = StartAwayFromSession(app);

        Send(app, steps, ClickMode("translating"), "outgoing-mode", 0);
        Assert.Equal("off", app.Mode);
        steps.AddRange([Shown(OutgoingNotice, "local engine"), Close(OutgoingNotice), Hidden(OutgoingNotice)]);

        var beforeTheme = app.Sent.Count;
        Assert.True(app.Settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        app.Settle();
        var themeUpdates = app.Sent.Skip(beforeTheme).ToArray();
        Assert.Contains(themeUpdates, message => (string?)JsonNode.Parse(message)?["theme"]?["choice"] == "dark");
        steps.AddRange(themeUpdates.Select(Deliver));
        steps.Add(Hidden(OutgoingNotice));

        Send(app, steps, ClickMode("translating"), "outgoing-mode", 1);
        Assert.Equal("off", app.Mode);
        var repeated = RunPage([.. steps, Shown(OutgoingNotice, "local engine"), Close(OutgoingNotice), Hidden(OutgoingNotice)]);
        Assert.Equal(2, Intents(repeated).Count());
    }

    [Fact]
    public void A_global_hotkey_reopens_the_same_refusal_after_the_page_closed_it()
    {
        using var app = new AppRig();
        var steps = Start(app);
        app.Tap(KeyboardKey.F9);
        steps.AddRange([Show(app), Close(OutgoingNotice), Hidden(OutgoingNotice), Click("nav-profiles")]);
        var before = app.Sent.Count;
        app.Tap(KeyboardKey.F9);
        var repeated = RunPage([.. steps, .. app.Sent.Skip(before).Select(Deliver), Shown(OutgoingNotice, "microphone")]);
        Assert.Empty(Intents(repeated));
    }

    [Theory]
    [InlineData(false, "No microphone", "nav-audio-devices", "Audio")]
    [InlineData(false, "No profile", "nav-profiles", "Profiles")]
    [InlineData(false, "local engine is not ready", "nav-engines", "Engines")]
    [InlineData(true, "No call app", "nav-audio-devices", "Audio")]
    public void Each_missing_item_opens_the_view_where_it_can_be_fixed(bool incoming, string item, string nav, string label)
    {
        using var app = new AppRig();
        // Incoming's call app has no setup line, so its banner stays whole on Session; Outgoing's lacks all have one.
        var steps = incoming ? Start(app) : StartAwayFromSession(app);
        var notice = incoming ? IncomingNotice : OutgoingNotice;
        Send(app, steps, incoming ? Click("incoming-on") : ClickMode("translating"),
            incoming ? "incoming-mode" : "outgoing-mode", 0);

        var page = RunPage([.. steps, Shown(notice, item), Remedy(notice, item), Inspect(new { nav, label })]);
        Assert.Single(Intents(page));
    }

    [Fact]
    public void When_the_engine_is_ready_again_the_outgoing_notice_offers_a_calm_switch_to_translating()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.Settle();
        var steps = StartAwayFromSession(app);

        Send(app, steps, ClickMode("translating"), "outgoing-mode", 0);
        steps.Add(Shown(OutgoingNotice, "local engine"));
        app.Local.SetReady(true);
        app.Settle();
        Assert.Equal("off", app.Mode);
        steps.AddRange([Show(app), Calm(OutgoingNotice, "Switch to Translating")]);
        RunPage([.. steps, Close(OutgoingNotice), Hidden(OutgoingNotice)]);

        Send(app, steps, Retry(OutgoingNotice, "Switch to Translating"), "outgoing-mode", 1);
        Assert.Equal("translating", app.Mode);
        var resumed = RunPage([.. steps, Hidden(OutgoingNotice)]);
        Assert.Equal(["translating"], resumed.ModesPressed());
    }

    [Fact]
    public void When_the_call_app_returns_the_incoming_notice_offers_a_calm_turn_incoming_on_action()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Settle();
        var steps = Start(app);

        Send(app, steps, Click("incoming-on"), "incoming-mode", 0);
        steps.Add(Shown(IncomingNotice, "Example Call is not running"));
        AddCallApp(app, 100);
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["on"]!);
        steps.AddRange([Show(app), Calm(IncomingNotice, "Turn Incoming on")]);
        RunPage([.. steps, Close(IncomingNotice), Hidden(IncomingNotice)]);

        Send(app, steps, Retry(IncomingNotice, "Turn Incoming on"), "incoming-mode", 1);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        Assert.Equal("off", app.Mode);
        var resumed = RunPage([.. steps, Hidden(IncomingNotice)]);
        Assert.Equal(["on"], resumed.IncomingModesPressed());
    }

    [Fact]
    public void Listening_resumes_when_the_call_app_returns_and_warns_when_it_exits_again()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var process = AddCallApp(app, 100);
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Settle();
        var steps = Start(app);
        steps.Add(Click("nav-incoming"));
        Send(app, steps, Click("listening"), "set-listening", 0);
        steps.Add(Click("nav-session"));
        Send(app, steps, ClickMode("pass-through"), "outgoing-mode", 1);
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        steps.AddRange([Show(app), Shown("listening-indicator", "Listening"), Hidden(ListeningNotice)]);

        app.Edge.RemoveProcess(process);
        app.Settle();
        steps.AddRange([Show(app), Hidden("listening-indicator"), Shown(ListeningNotice, "Example Call is not running"),
            Close(ListeningNotice), Hidden(ListeningNotice)]);

        var replacement = AddCallApp(app, 101);
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        steps.AddRange([Show(app), Shown("listening-indicator", "Listening"), Hidden(ListeningNotice)]);

        app.Edge.RemoveProcess(replacement);
        app.Settle();
        var repeated = RunPage([.. steps, Show(app), Hidden("listening-indicator"),
            Shown(ListeningNotice, "Example Call is not running"), Close(ListeningNotice), Hidden(ListeningNotice)]);
        Assert.Equal(2, Intents(repeated).Count());
        Assert.True(app.Settings.Current.Listening);
        Assert.False((bool)app.View["incoming"]!["on"]!);
    }

    [Fact]
    public void A_headphone_test_names_the_lost_output_and_returns_its_warning_on_a_second_loss()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        var steps = Start(app);

        Send(app, steps, Click("start-headphone-test"), "start-headphone-test", 0);
        steps.AddRange([Shown("headphone-test-status", "Hold F8"), Click(AwayFromSession)]);
        headphones.Remove();
        app.Settle();
        Assert.False((bool)app.View["headphoneTest"]!["active"]!);
        steps.AddRange([Show(app), Shown(TestNotice, "headphones"), Close(TestNotice), Hidden(TestNotice)]);

        headphones.Return();
        app.Settle();
        steps.AddRange([Show(app), Click("nav-session")]);
        Send(app, steps, Click("start-headphone-test"), "start-headphone-test", 1);
        steps.AddRange([Shown("headphone-test-status", "Hold F8"), Hidden(TestNotice), Click(AwayFromSession)]);

        headphones.Remove();
        app.Settle();
        var repeated = RunPage([.. steps, Show(app), Click("nav-session"), Hidden("headphone-test-status"), Click(AwayFromSession), Shown(TestNotice, "headphones"),
            Remedy(TestNotice, "headphones"), Inspect(new { nav = "nav-audio-devices", label = "Audio" })]);
        Assert.Equal(2, Intents(repeated).Count());
        Assert.Equal("off", app.Mode);
    }

    // "status inside the card it belongs to": a refusal stays in the Gemini card; a confirmation, an unchecked key's
    // included, is a short-lived toast, and the card's status line says whether the key is checked.
    [Theory]
    [InlineData(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved, "Gemini accepted", true, true)]
    [InlineData(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged, "Google rejected", false, false)]
    [InlineData(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved, "saved as unchecked", true, false)]
    public void A_key_check_finishing_after_navigation_says_a_refusal_only_in_the_gemini_card_and_confirms_an_acceptance_in_a_toast(
        GeminiKeyCheckResult verdict, GeminiKeyChange change, string words, bool stored, bool checkedKey)
    {
        var engine = new ScriptedGeminiEngine { Check = _ => Task.FromResult(new GeminiKeyEntryResult(verdict, change)) };
        using var app = new AppRig(gemini: engine);
        var steps = Start(app);
        steps.Insert(0, HeadlessPageInspection.InstallPageTimers());
        steps.AddRange([Click("nav-engines"), Click("gemini-engine-row"), TypeIn("gemini-key", "synthetic-key-for-tests-ABCD")]);

        Send(app, steps, Click("save-gemini-key"), "enter-cloud-key", 0, Click("nav-session"));
        Assert.Equal((stored, checkedKey), (engine.KeyStatus.IsStored, engine.KeyStatus.IsChecked));
        PageStep[] inEngines = stored
            ? [Hidden(KeyNotice)]
            : [Inspect(new { banner = KeyNotice, shown = true, text = words, card = "gemini-engine-card", hit = ".message-close" })];
        var page = RunPage([.. steps, Hidden(KeyNotice), Click("nav-engines"), .. inEngines, Click("nav-profiles"), Hidden(KeyNotice)]);
        Assert.Single(Intents(page));
        Assert.Empty(page.FieldValues["gemini-key"]);
        var toasts = HeadlessPageInspection.ToastsShown(page);
        if (stored)
        {
            Assert.Contains(words, Assert.Single(toasts), StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(toasts);
        }
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    public void A_missing_item_and_its_close_button_are_reachable_in_both_themes(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig(withCable: false);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);

        var page = RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click(AwayFromSession),
            Inspect(new { button = "#refusal .message-close" }),
            Inspect(new { button = "#refusal [data-lack=virtual-microphone] button" }),
            HeadlessPageInspection.NoHorizontalOverflow()], """
                function inspectPage({ button }) {
                  const control = document.querySelector(button);
                  control.scrollIntoView({ block: 'nearest' });
                  const box = control.getBoundingClientRect();
                  const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                  if (!box.width || !box.height || !control.contains(hit)) throw new Error(button + ' is unreachable');
                }
                """);
        Assert.False(page.IsHidden("refusal"));
    }

    [Fact]
    public void Closing_a_focused_key_verdict_returns_visible_focus_to_the_key_field()
    {
        // A rejection is the verdict that stays in the card; a confirmation is a toast with nothing to close.
        using var app = new AppRig(gemini: new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged)),
        });
        var steps = Start(app);
        steps.AddRange([Click("nav-engines"), Click("gemini-engine-row"), TypeIn("gemini-key", "synthetic-key-for-tests-ABCD")]);
        Send(app, steps, Click("save-gemini-key"), "enter-cloud-key", 0);
        RunAtCssViewport(800, 580, [.. steps, Inspect(new { })], """
            function inspectPage() {
              const close = document.querySelector('#gemini-key-feedback .message-close');
              close.scrollIntoView({ block: 'end' });
              close.focus({ preventScroll: true });
              close.click();
              const input = document.getElementById('gemini-key');
              const box = input.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + 4, box.top + box.height / 2);
              if (document.activeElement !== input || hit !== input) throw new Error('Key field focus is clipped');
            }
            """);
    }

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(667, 325, true)]
    public void A_new_incoming_refusal_is_visible_above_the_fold_with_an_outgoing_refusal_open(
        int width, int height, bool headphoneTest)
    {
        using var app = new AppRig(withCable: false);
        if (headphoneTest)
        {
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
        }
        var steps = Start(app);
        if (headphoneTest)
        {
            Assert.True((bool)app.PageAsks(30, "start-headphone-test")["accepted"]!);
            steps.AddRange([Show(app), Click("nav-general")]);
        }
        app.Tap(KeyboardKey.F9);
        steps.Add(Show(app));
        Send(app, steps, Click("incoming-on"), "incoming-mode", 0);

        RunInFrame(width, height, [.. steps, Inspect(new { }), Click("nav-general"), WithinViewport("nav-general")], """
            function inspectPage() {
              const title = document.querySelector('#incoming-refusal .refusal-title');
              const box = title.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + 4, box.top + box.height / 2);
              if (!title.contains(hit)) throw new Error('Fresh Incoming refusal is clipped');
            }
            """);
    }

    [Fact]
    public void A_new_refusal_keeps_the_focused_Settings_item_visible_in_the_short_message_strip()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        var active = Show(app);
        Assert.False((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        RunInFrame(667, 325, [active, Click("nav-general"), Inspect(new { focus = true }),
            Show(app), Inspect(new { focus = false })], """
            function inspectPage({ focus }) {
              const item = document.getElementById('nav-general');
              if (focus) item.focus();
              const box = item.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (document.activeElement !== item || !item.contains(hit) || box.bottom > innerHeight + 0.5) throw new Error('Focused Settings item is clipped');
            }
            """);
    }

    [Fact]
    public void A_new_warning_preserves_the_visible_keyboard_action_in_another_warning()
    {
        using var app = new AppRig(withCable: false);
        var steps = Start(app);
        app.Tap(KeyboardKey.F9);
        steps.AddRange([Show(app), Inspect(new { focus = true })]);
        app.PageAsksIncoming("on", id: 1);
        RunAtCssViewport(800, 580, [.. steps, Show(app), Inspect(new { focus = false })], """
            function inspectPage({ focus }) {
              const close = document.querySelector('#refusal .message-close');
              if (focus) close.focus();
              const box = close.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (document.activeElement !== close || !close.contains(hit)) throw new Error('Focused warning is clipped');
            }
            """);
    }

    [Fact]
    public void Listening_capturing_the_call_app_resolves_an_earlier_incoming_capture_failure()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var process = AddCallApp(app, 100);
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Settle();
        var steps = Start(app);
        Send(app, steps, ClickMode("pass-through"), "outgoing-mode", 0);
        process.RefusesToOpen = true;
        Send(app, steps, Click("incoming-on"), "incoming-mode", 1);
        steps.Add(Shown(IncomingNotice, "could not capture"));
        process.RefusesToOpen = false;
        steps.Add(Click("nav-incoming"));
        Send(app, steps, Click("listening"), "set-listening", 2);
        steps.Add(Click("nav-session"));
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        steps.AddRange([Show(app), Calm(IncomingNotice, "Turn Incoming on")]);
        steps.Add(Click("nav-incoming"));
        Send(app, steps, Click("listening"), "set-listening", 3);
        steps.Add(Click("nav-session"));
        Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
        steps.AddRange([Show(app), Calm(IncomingNotice, "Turn Incoming on"), Close(IncomingNotice), Hidden(IncomingNotice)]);

        process.RefusesToOpen = true;
        steps.Add(Click("nav-incoming"));
        Send(app, steps, Click("listening"), "set-listening", 4);
        steps.Add(Click("nav-session"));
        app.WaitForView(view => view["incoming"]?["listeningBlocked"] is not null);
        RunPage([.. steps, Show(app), Shown(IncomingNotice, "could not capture")]);
    }

    private static StandInProcess AddCallApp(AppRig app, int pid) =>
        app.Edge.AddProcess(pid, 0, 200 + pid, CallApp.Path, CallApp.ProductName, CallApp.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));

    private static List<PageStep> Start(AppRig app)
    {
        app.PageLoaded();
        return [.. app.Sent.Select(Deliver)];
    }

    // On Session a refusal whose lacks the setup list names gives way to it (SetupRefusalPageTests); elsewhere it lists them.
    private const string AwayFromSession = "nav-profiles";

    private static List<PageStep> StartAwayFromSession(AppRig app) => [.. Start(app), Click(AwayFromSession)];

    // HeadlessPage replays a prefix. Preserve the page's intent IDs and deliver the actual replies at the same point.
    private static void Send(AppRig app, List<PageStep> steps, PageStep click, string name, int previousIntents,
        PageStep? beforeReplies = null)
    {
        steps.Add(click);
        var posted = Assert.Single(Intents(RunPage([.. steps])).Skip(previousIntents));
        Assert.Equal(name, (string?)JsonNode.Parse(posted)!["name"]);
        var before = app.Sent.Count;
        app.PageSays(posted);
        app.Settle();
        if (beforeReplies is not null)
        {
            steps.Add(beforeReplies);
        }
        steps.AddRange(app.Sent.Skip(before).Select(Deliver));
    }

    private static PageStep Shown(string banner, string text) => Inspect(new { banner, shown = true, text });
    private static PageStep Hidden(string banner) => Inspect(new { banner, shown = false });
    private static PageStep Close(string banner) => Inspect(new { banner, close = true });
    private static PageStep Remedy(string banner, string item) => Inspect(new { banner, item });
    private static PageStep Calm(string banner, string action) => Inspect(new { banner, calm = true, action });
    private static PageStep Retry(string banner, string action) => Inspect(new { banner, action });

    private static PageRun RunPage(PageStep[] steps) => RunAtCssViewport(1040, 720, steps, InspectMessages);

    private const string InspectMessages = """
        function inspectPage(expected) {
          const { banner, shown, text, card, close, item, calm, action, nav, label } = expected;
          const normalized = (value) => value.replace(/\s+/g, ' ').trim().toLowerCase();
          const visible = (node) => Boolean(node?.getClientRects().length && getComputedStyle(node).visibility === 'visible');
          const name = (node) => {
            const labels = (node.getAttribute('aria-labelledby') || '').split(/\s+/)
              .map((id) => document.getElementById(id)?.textContent).join(' ').trim();
            return normalized(labels || node.getAttribute('aria-label') || node.innerText || '');
          };
          const require = (condition, message) => { if (!condition) throw new Error(message); };
          const buttons = (scope) => Array.from(scope.querySelectorAll('button, [role="button"]'))
            .filter((node) => visible(node) && !node.matches(':disabled, [aria-disabled="true"]'));
          const only = (matches, description) => {
            require(matches.length === 1, `Expected one ${description}, found ${matches.length}`);
            return matches[0];
          };

          if (nav) {
            const control = document.getElementById(nav);
            const destination = document.getElementById(control?.getAttribute('aria-controls'));
            require(visible(control) && name(control) === normalized(label) &&
              control.getAttribute('aria-current') === 'page' && visible(destination), `Expected the ${label} view`);
            return;
          }

          const panel = document.getElementById(banner);
          if (shown !== undefined) {
            require(visible(panel) === shown, `Expected #${banner} to be ${shown ? 'shown' : 'hidden'}`);
          }
          if (text) require(normalized(panel.innerText).includes(normalized(text)), `#${banner} should say ${text}`);
          if (card) require(document.getElementById(card)?.contains(panel), `#${banner} should be inside #${card}`);
          if (expected.hit) {
            const control = panel.querySelector(expected.hit);
            const box = control.getBoundingClientRect();
            const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            require(control.contains(hit), `Clipped control in #${banner}`);
          }
          if (close || item || action) require(visible(panel), `Expected a visible #${banner} before using its controls`);
          if (close) only(buttons(panel).filter((button) => /^(close|dismiss)\b/i.test(name(button))), `close button in #${banner}`).click();
          if (item) {
            const row = only(Array.from(panel.querySelectorAll('li, [role="listitem"]'))
              .filter((node) => visible(node) && normalized(node.innerText).includes(normalized(item))), `missing item about ${item}`);
            only(buttons(row), `remedy button for ${item}`).click();
          }
          if (action) {
            const retry = only(buttons(panel).filter((button) => name(button) === normalized(action)), `button named ${action}`);
            if (calm) {
              const alarm = '[role="alert"], [aria-live="assertive"], .danger';
              const neutral = document.createElement('span');
              neutral.style.backgroundColor = 'var(--surface)';
              panel.append(neutral);
              const surface = getComputedStyle(neutral).backgroundColor;
              neutral.remove();
              require(getComputedStyle(panel).backgroundColor === surface, `#${banner} still looks like an alarm`);
              require(!retry.closest(alarm) && !Array.from(panel.querySelectorAll(alarm)).some(visible),
                `#${banner} still presents a restored prerequisite as an alarm`);
            } else {
              retry.click();
            }
          }
        }
        """;
}
