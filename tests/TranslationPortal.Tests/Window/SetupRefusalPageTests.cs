using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A refused switch said once on Session, through the composed app and headless Edge: "on Session the banner should give
/// way to the setup list", while the window still names what is missing and what the user does (G21) wherever that list
/// does not; and "give a failed save the refusal's look" (State: Settings).
/// </summary>
public sealed class SetupRefusalPageTests
{
    private const string Outgoing = "refusal";
    private const string Incoming = "incoming-refusal";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    // Everything present but the engine and the virtual microphone: the setup list shows those two rows unready, the
    // devices and the profile ready.
    private static AppRig EngineAndCableMissing(ThemeChoice theme = ThemeChoice.Light)
    {
        var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Settle();
        app.PageLoaded();
        return app;
    }

    private static PageStep Compact(string banner, params string[] named) => Inspect(new { banner, compact = true, named });
    // The whole banner: its listed lacks numbered, one of them read with its fix.
    private static PageStep Whole(string banner, int lacks, string item, string fix) => Inspect(new { banner, compact = false, lacks, item, fix });
    private static PageStep Hidden(string banner) => Inspect(new { banner, hidden = true });

    private static PageRun RunPage(int width, int height, PageStep[] steps) => RunAtCssViewport(width, height, steps, Inspection);

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void On_Session_an_outgoing_refusal_gives_way_to_the_setup_rows_naming_its_lacks(int width, int height, ThemeChoice theme)
    {
        using var app = EngineAndCableMissing(theme);
        app.Tap(KeyboardKey.F9);
        Assert.Equal("off", app.Mode);

        RunPage(width, height, [.. app.Sent.Select(Deliver), Compact(Outgoing, "engine", "virtual-microphone"), NoHorizontalOverflow()]);
    }

    [Fact]
    public void Turning_Incoming_on_with_no_call_app_keeps_the_whole_banner_beside_the_setup_list()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.False((bool)app.PageAsks(900, "incoming-mode", new JsonObject { ["mode"] = "on" })["accepted"]!);
        app.Settle();

        var page = RunPage(800, 580, [.. app.Sent.Select(Deliver), Whole(Incoming, 4, "No call app", "Open Audio")]);

        Assert.False(page.IsHidden("session-readiness"));
    }

    [Fact]
    public void Incoming_under_its_own_profile_names_a_language_the_engine_lacks_in_full()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetLanguages(Language.English, Language.Japanese);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        // The outgoing profile's mismatch is what Session's engine line names; Incoming's own is not.
        var outgoing = app.Settings.CreateProfile("Out", Language.MandarinChinese, Language.English, "").ProfileId!;
        var incoming = app.Settings.CreateProfile("In", Language.MandarinChinese, Language.Japanese, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(outgoing).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(incoming).IsSaved);
        app.Settle();
        app.PageLoaded();
        Assert.False((bool)app.PageAsks(900, "incoming-mode", new JsonObject { ["mode"] = "on" })["accepted"]!);
        app.Settle();
        Assert.Equal(["engine-language"], app.View["incoming"]!["lacks"]!.AsArray().Select(lack => (string?)lack));

        RunPage(800, 580, [.. app.Sent.Select(Deliver), Whole(Incoming, 1, "Mandarin Chinese", "Open Engines")]);
    }

    [Fact]
    public void The_banner_names_its_lacks_again_away_from_Session_or_once_an_entry_hides_the_list_and_keeps_its_dismissal()
    {
        using var app = EngineAndCableMissing();
        app.Tap(KeyboardKey.F9);
        PageStep[] refused = [.. app.Sent.Select(Deliver)];
        var entry = Deliver(WindowMessages.Entry(new TranscriptEntry(1, 1, Direction.Incoming, "Hello", null, UtteranceOutcome.Heard, null)));

        RunPage(800, 580, [
            .. refused, Compact(Outgoing, "engine", "virtual-microphone"),
            Click("nav-profiles"), Whole(Outgoing, 2, "local engine", "Open Engines"), Whole(Outgoing, 2, "virtual microphone", "Open Audio"),
            Click("nav-session"), Compact(Outgoing, "engine", "virtual-microphone"),
            entry, Whole(Outgoing, 2, "local engine", "Open Engines"), Whole(Outgoing, 2, "virtual microphone", "Open Audio"),
        ]);

        var before = app.Sent.Count;
        Assert.True(app.Settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        app.Settle();
        PageStep[] dismissed = [.. refused, Inspect(new { banner = Outgoing, close = true }), Hidden(Outgoing),
            .. app.Sent.Skip(before).Select(Deliver), Hidden(Outgoing)];
        before = app.Sent.Count;
        app.Tap(KeyboardKey.F9);
        RunPage(800, 580, [.. dismissed, .. app.Sent.Skip(before).Select(Deliver), Compact(Outgoing, "engine", "virtual-microphone")]);
    }

    [Fact]
    public void A_restored_banner_on_Session_keeps_its_calm_retry_and_no_setup_line()
    {
        using var app = EngineAndCableMissing();
        app.Tap(KeyboardKey.F9);
        PageStep[] refused = [.. app.Sent.Select(Deliver)];
        var before = app.Sent.Count;
        app.Local.SetReady(true);
        app.Edge.AddVirtualCable(StandInAudioEdge.Stereo48k);
        app.Settle();

        RunPage(800, 580, [.. refused, Compact(Outgoing, "engine", "virtual-microphone"), .. app.Sent.Skip(before).Select(Deliver),
            Inspect(new { banner = Outgoing, restored = "Switch to Translating" })]);
    }

    [Fact]
    public void A_failed_save_says_Not_saved_with_the_alert_and_a_neutral_note_has_neither()
    {
        using var app = new AppRig();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "light", 1)["accepted"]!);
        }
        app.Settle();
        var reason = (string?)JsonNode.Parse(app.Sent.Last(message => message.Contains("\"save-feedback\"", StringComparison.Ordinal)))!["text"];
        var answer = app.PageAsks(901, "no-such-intent");
        Assert.False((bool)answer["accepted"]!);

        var page = RunPage(800, 580, [.. app.Sent.Select(Deliver), Inspect(new { failure = "save-feedback", title = "Not saved" }),
            Inspect(new { neutral = "note" })]);

        Assert.Equal(reason, page.TextOf("save-feedback-text"));
        Assert.Equal((string?)answer["reason"], page.TextOf("note-text"));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Download_models_refusal_stays_where_pressed_keeps_focus_and_clears_when_accepted(int width, int height)
    {
        using var app = new AppRig();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        // With no local model store attached, the composed host refuses download-local-models.
        var refusalAnswer = app.PageAsks(901, "download-local-models");
        Assert.False((bool)refusalAnswer["accepted"]!);
        var reason = (string)refusalAnswer["reason"]!;
        var notDownloaded = WindowMessages.LocalModels(new LocalModelsState(false, false, 5_000_000_000L, null, null), removing: false, keptBytes: 0);

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(notDownloaded)], "", page =>
        {
            double[][] RowButtonEdges() => page.Evaluate<double[][]>(
                "['setup-devices', 'setup-profile', 'setup-virtual-microphone'].map(id => { const r = document.getElementById(id).getBoundingClientRect(); return [r.left, r.right]; })");

            var beforeEdges = RowButtonEdges();
            page.ClickId("setup-engine");
            var firstId = (long)JsonNode.Parse(page.Intents().Last())!["id"]!;
            page.Deliver(WindowMessages.Answer(firstId, new IntentAnswer(false, reason)));

            // Shown beside the Engine row, tied to its button, focus kept, Engines' hidden note untouched (one live region), no toast.
            Assert.False(page.Evaluate<bool>("document.getElementById('setup-engine-refusal').hidden"));
            Assert.Equal(reason, page.TextOf("setup-engine-refusal"));
            Assert.Equal("status", page.Evaluate<string>("document.getElementById('setup-engine-refusal').getAttribute('role') ?? ''"));
            Assert.Contains("setup-engine-refusal", page.Evaluate<string>("document.getElementById('setup-engine').getAttribute('aria-describedby') ?? ''"), StringComparison.Ordinal);
            Assert.Equal("setup-engine", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.True(page.Evaluate<bool>("document.getElementById('local-model-note').hidden && document.getElementById('local-model-note').textContent === ''"));
            Assert.True(page.Evaluate<bool>("!document.querySelector('#toasts > *')"));

            var afterEdges = RowButtonEdges();
            for (var i = 0; i < beforeEdges.Length; i++)
            {
                Assert.True(Math.Abs(beforeEdges[i][0] - afterEdges[i][0]) <= 0.5 && Math.Abs(beforeEdges[i][1] - afterEdges[i][1]) <= 0.5,
                    $"Row {i} button shifted horizontally from [{beforeEdges[i][0]}, {beforeEdges[i][1]}] to [{afterEdges[i][0]}, {afterEdges[i][1]}].");
            }

            // Retrying from the still-focused button by Enter, when accepted, clears the refusal in both places.
            page.KeyWithText("Enter", 13, "\r");
            var secondId = (long)JsonNode.Parse(page.Intents().Last())!["id"]!;
            Assert.NotEqual(firstId, secondId);
            page.Deliver(WindowMessages.Answer(secondId, new IntentAnswer(true, "The local models are downloading.")));
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine-refusal').hidden && document.getElementById('setup-engine-refusal').textContent === ''"));
            Assert.DoesNotContain("setup-engine-refusal", page.Evaluate<string>("document.getElementById('setup-engine').getAttribute('aria-describedby') ?? ''"), StringComparison.Ordinal);

            // Pressing on Engines shows the refusal on Engines only, and a later accepted press clears both.
            page.ClickId("nav-engines");
            page.ClickId("download-local-models");
            var thirdId = (long)JsonNode.Parse(page.Intents().Last())!["id"]!;
            page.Deliver(WindowMessages.Answer(thirdId, new IntentAnswer(false, reason)));
            Assert.False(page.Evaluate<bool>("document.getElementById('local-model-note').hidden"));
            Assert.Equal(reason, page.TextOf("local-model-note"));
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine-refusal').hidden && document.getElementById('setup-engine-refusal').textContent === ''"));

            page.ClickId("download-local-models");
            var fourthId = (long)JsonNode.Parse(page.Intents().Last())!["id"]!;
            page.Deliver(WindowMessages.Answer(fourthId, new IntentAnswer(true, "The local models are downloading.")));
            Assert.True(page.Evaluate<bool>("document.getElementById('local-model-note').hidden && document.getElementById('local-model-note').textContent === ''"));
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine-refusal').hidden"));
            return true;
        });
    }

    private const string Inspection = """
        function inspectPage(expected) {
          const require = (condition, message) => { if (!condition) throw new Error(message); };
          const visible = (node) => Boolean(node && node.getClientRects().length && getComputedStyle(node).visibility === 'visible');
          const normal = (text) => text.replace(/\s+/g, ' ').trim().toLowerCase();
          if (expected.failure) {
            const panel = document.getElementById(expected.failure);
            require(visible(panel), 'The failed save is not shown');
            const icon = panel.querySelector('.i-alert');
            require(visible(icon) && getComputedStyle(icon).backgroundColor === getComputedStyle(document.querySelector('#refusal > .i-alert')).backgroundColor,
              'The failed save has no alert icon in the refusal colour');
            const title = panel.querySelector('.message-title');
            require(visible(title) && title.textContent.trim() === expected.title && Number(getComputedStyle(title).fontWeight) >= 600,
              'The failed save has no bold title "' + expected.title + '"');
            return;
          }
          if (expected.neutral) {
            const panel = document.getElementById(expected.neutral);
            require(visible(panel), 'The note is not shown');
            require(![...panel.querySelectorAll('.i-alert, .message-title')].some(visible), 'The note wears the failure look');
            return;
          }
          const panel = document.getElementById(expected.banner);
          if (expected.hidden) {
            require(!visible(panel), '#' + expected.banner + ' is shown');
            return;
          }
          require(visible(panel), '#' + expected.banner + ' is not shown');
          const rows = [...panel.querySelectorAll('.lacks li')].filter(visible);
          const line = panel.querySelector('.gives-way');
          if (expected.close) {
            panel.querySelector('.message-close').click();
            return;
          }
          if (expected.restored) {
            require(!visible(line) && !panel.matches('.danger'), 'The restored banner still gives way or alarms');
            require([...panel.querySelectorAll('button')].some((button) => visible(button) && button.textContent.trim() === expected.restored),
              'The restored banner has no ' + expected.restored);
            return;
          }
          if (expected.compact) {
            require(visible(line) && line.textContent === 'Finish the setup below', 'The banner does not give way to the setup list');
            require(rows.length === 0, 'The banner still lists ' + rows.length + ' lacks');
            const close = panel.querySelector('.message-close');
            const box = close.getBoundingClientRect();
            require(visible(close) && close.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2)),
              'The close control is not reachable');
            const region = document.getElementById('setbacks');
            require(region.scrollHeight <= region.clientHeight + 1 && panel.scrollHeight <= panel.clientHeight + 1,
              'The banner scrolls inside itself: ' + region.scrollHeight + '/' + region.clientHeight);
            const readiness = document.getElementById('session-readiness');
            require(visible(readiness), 'The setup list is not shown');
            const named = [...readiness.querySelectorAll('li.is-named')].map((row) => row.querySelector('button').id.replace('setup-', '')).sort();
            require(JSON.stringify(named) === JSON.stringify([...expected.named].sort()), 'The rows marked are ' + JSON.stringify(named));
            return;
          }
          require(!visible(line), 'The banner gave way where the setup list does not name its lacks');
          require(rows.length === expected.lacks && rows.every((candidate) => candidate.querySelector('.says').textContent.trim()),
            'The banner lists ' + rows.length + ' lacks: ' + panel.innerText);
          const row = rows.find((candidate) => normal(candidate.innerText).includes(normal(expected.item)));
          require(row, 'The banner does not list ' + expected.item + ': ' + panel.innerText);
          require([...row.querySelectorAll('button')].some((button) => visible(button) && button.textContent.trim() === expected.fix),
            'The listed lack has no ' + expected.fix);
        }
        """;
}
