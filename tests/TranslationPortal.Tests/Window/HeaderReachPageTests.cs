using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The header's direction switches as targets and tab stops: every segment at least 44 × 32 px on one header row from
/// the smallest admitted window up, both switches whole and Listening inside the window on monitor-clamped clients,
/// one Tab stop per switch, and arrow keys that move focus without switching (G6, G25, G26, G30).
/// </summary>
public sealed class HeaderReachPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    /// <summary>
    /// Everything present with Listening active, the outgoing direction switched to <paramref name="mode"/> by the page,
    /// the original volume at <paramref name="originalVolume"/>.
    /// </summary>
    private static AppRig Listening(string mode, ThemeChoice theme = ThemeChoice.Light, double originalVolume = 0)
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        Assert.True(app.Settings.SetOutgoingOriginalVolume(originalVolume).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        app.PageLoaded();
        Assert.True((bool)app.PageAsks(mode, 1)["accepted"]!);
        app.Settle();
        Assert.True((bool)app.View["incoming"]!["listeningActive"]!);
        return app;
    }

    public static TheoryData<int, int, ThemeChoice> AdmittedViewports()
    {
        TheoryData<int, int, ThemeChoice> cases = new();
        foreach (var (width, height) in new[] { (800, 580), (1080, 720), (1280, 800) })
        {
            cases.Add(width, height, ThemeChoice.Light);
            cases.Add(width, height, ThemeChoice.Dark);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(AdmittedViewports))]
    public void Every_direction_segment_is_at_least_44_by_32_on_one_header_row(int width, int height, ThemeChoice theme)
    {
        using var app = Listening("translating", theme, originalVolume: 0.5);
        RunAtCssViewport(width, height,
            [.. app.Sent.Select(Deliver), NoHorizontalOverflow(), ControlsFit(".status", ".seg, .chip"), Inspect(new { large = true, row = true })],
            Inspection);
    }

    [Theory]
    [InlineData(230, 500)]
    [InlineData(304, 500)]
    [InlineData(320, 500)]
    [InlineData(374, 500)]
    [InlineData(440, 500)]
    public void A_monitor_clamped_header_keeps_both_switches_whole_and_its_warnings_inside_the_window(int width, int height)
    {
        using var app = Listening("translating", originalVolume: 0.5);
        Assert.True((bool)app.View["outgoing"]!["carriesOwnVoice"]!);
        RunInFrame(width, height,
            [.. app.Sent.Select(Deliver), NoHorizontalOverflow(), Inspect(new { faces = true, warnings = true, engine = width >= 300 })], Inspection);
    }

    [Theory]
    [InlineData(230, 500)]
    [InlineData(800, 580)]
    [InlineData(1080, 720)]
    [InlineData(1084, 720)]
    public void Listening_stays_inside_the_window_on_Profiles_with_Incoming_off(int width, int height)
    {
        using var app = Listening("pass-through");
        Assert.False((bool)app.View["incoming"]!["on"]!);
        RunInFrame(width, height,
            [.. app.Sent.Select(Deliver), Click("nav-profiles"), NoHorizontalOverflow(), Inspect(new { listening = true })], Inspection);
    }

    [Theory]
    [InlineData(230, 300)]
    [InlineData(300, 300)]
    [InlineData(440, 300)]
    [InlineData(560, 384)]
    public void Listening_paused_stays_whole_on_a_monitor_clamped_header(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 1)["accepted"]!);
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
        RunInFrame(width, height,
            [.. app.Sent.Select(Deliver), Inspect(new { dismiss = true }), NoHorizontalOverflow(), Inspect(new { paused = true, faces = true })], Inspection);
    }

    [Fact]
    public void Each_switch_is_one_tab_stop_whose_arrows_move_focus_and_only_Enter_or_Space_switches()
    {
        using var app = Listening("pass-through");
        var run = RunAtCssViewport(1280, 800,
            [
                .. app.Sent.Select(Deliver),
                Inspect(new { stops = new[] { "outgoing-pass-through", "incoming-off" } }),
                PressKey("outgoing-pass-through", "ArrowRight"),
                Inspect(new { focused = "outgoing-translating", stops = new[] { "outgoing-translating", "incoming-off" } }),
                // A new view while a keyboard user is inside the group keeps their place.
                Deliver(app.View.ToJsonString()),
                Inspect(new { focused = "outgoing-translating", stops = new[] { "outgoing-translating", "incoming-off" } }),
                PressKey("outgoing-translating", "ArrowRight"),
                Inspect(new { focused = "outgoing-off" }),
                PressKey("outgoing-off", "ArrowLeft"),
                Inspect(new { focused = "outgoing-translating" }),
                PressKey("outgoing-translating", "Home"),
                Inspect(new { focused = "outgoing-off" }),
                PressKey("outgoing-off", "End"),
                Inspect(new { focused = "outgoing-translating" }),
                PressKey("incoming-off", "ArrowRight"),
                Inspect(new { focused = "incoming-on" }),
                PressKey("incoming-on", "ArrowLeft"),
                Inspect(new { focused = "incoming-off" }),
                // Leaving the group gives its stop back to the pressed segment.
                FocusId("engine-chip"),
                Inspect(new { stops = new[] { "outgoing-pass-through", "incoming-off" } }),
                PressKey("outgoing-translating", "Enter"),
                PressKey("incoming-on", " "),
            ], Inspection);

        var intents = run.Posted.Select(posted => JsonNode.Parse(posted)!).Where(posted => (string?)posted["type"] == "intent").ToList();
        Assert.Equal(["outgoing-mode translating", "incoming-mode on"],
            intents.Where(intent => (string?)intent["name"] is "outgoing-mode" or "incoming-mode")
                .Select(intent => (string?)intent["name"] + " " + (string?)intent["arguments"]!["mode"]));
    }

    private const string Inspection = """
        function inspectPage({ dismiss, large, row, faces, warnings, engine, listening, paused, stops, focused }) {
          if (dismiss) {
            document.querySelector('#listening-missing .message-close').click();
            return;
          }
          const fail = (message) => { throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight); };
          const box = (element) => element.getBoundingClientRect();
          const name = (element) => element.id || element.textContent.trim();
          const header = document.querySelector('header.status');
          const segments = [...header.querySelectorAll('.segmented .seg')];
          if (segments.length !== 5) fail('Expected five direction segments');
          const inside = (element) => {
            const rect = box(element);
            return rect.width > 0 && rect.left >= 0 && rect.top >= 0 && rect.right <= innerWidth + 0.5 && rect.bottom <= innerHeight;
          };
          if (large) {
            for (const segment of segments) {
              const rect = box(segment);
              if (rect.width < 44 || rect.height < 32) fail(name(segment) + ' is ' + rect.width + ' x ' + rect.height);
            }
          }
          if (row) {
            const main = ['.mode', '.incoming-mode', '#engine-chip', '#profile-chip'].map((selector) => box(header.querySelector(selector)));
            for (let i = 1; i < main.length; i++) {
              if (Math.min(main[i - 1].bottom, main[i].bottom) <= Math.max(main[i - 1].top, main[i].top) || main[i - 1].right > main[i].left) {
                fail('The switches and chips are not one row in order: ' + JSON.stringify(main.map((each) => [each.left, each.top, each.width])));
              }
            }
          }
          if (faces) {
            // Every switch face hit-tests to its own segment, edge to edge.
            for (const segment of segments) {
              const rect = box(segment);
              if (!inside(segment)) fail(name(segment) + ' is outside the window: ' + JSON.stringify(rect));
              for (const x of [rect.left + 2, rect.left + rect.width / 2, rect.right - 2]) {
                for (const y of [rect.top + 2, rect.top + rect.height / 2, rect.bottom - 2]) {
                  const hit = document.elementFromPoint(x, y);
                  if (!segment.contains(hit)) fail(name(segment) + ' at ' + x + ',' + y + ' is covered by ' + (hit?.id || hit?.className));
                }
              }
            }
          }
          if (warnings) {
            // Below 300 px the Engine chip gives its row back; its view stays one click away on the rail.
            for (const id of engine ? ['listening-indicator', 'outgoing-now', 'engine-name'] : ['listening-indicator', 'outgoing-now']) {
              const element = document.getElementById(id);
              if (!inside(element) || !window.standInTextVisible(element)) fail('#' + id + ' is not inside the window: ' + JSON.stringify(box(element)));
            }
            if (!document.getElementById('outgoing-now').classList.contains('is-own-voice')) fail('The own-voice warning is not shown');
          }
          if (listening) {
            const indicator = document.getElementById('listening-indicator');
            if (!inside(indicator) || !window.standInTextVisible(indicator)) fail('Listening is not inside the window: ' + JSON.stringify(box(indicator)));
            const rect = box(indicator);
            const chip = box(document.getElementById('engine-chip'));
            if (Math.min(rect.right, chip.right) > Math.max(rect.left, chip.left) && Math.min(rect.bottom, chip.bottom) > Math.max(rect.top, chip.top)) {
              fail('Listening overlaps the Engine chip');
            }
          }
          if (paused) {
            const summary = document.getElementById('listening-blocked-summary');
            if (!inside(summary) || !window.standInTextVisible(summary)) fail('Listening paused is not whole inside the window: ' + JSON.stringify(box(summary)));
          }
          if (stops) {
            const groups = [...header.querySelectorAll('.segmented')];
            groups.forEach((group, index) => {
              const reachable = [...group.querySelectorAll('.seg')].filter((segment) => segment.tabIndex >= 0 && !segment.disabled);
              if (reachable.length !== 1 || reachable[0].id !== stops[index]) {
                fail(group.getAttribute('aria-label') + ' Tab stops are ' + JSON.stringify(reachable.map(name)));
              }
            });
          }
          if (focused && document.activeElement?.id !== focused) fail('Focus is on ' + (document.activeElement?.id || document.activeElement?.tagName));
        }
        """;
}
