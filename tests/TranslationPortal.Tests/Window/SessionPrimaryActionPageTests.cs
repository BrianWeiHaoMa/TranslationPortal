using System.Text.Json.Nodes;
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
/// Session keeps at most one primary button: the first unready setup row's first action button while any row is
/// unready (leaving Start translating secondary whenever it also shows), and Start translating alone once every
/// setup row is ready and Start translating is shown (G21).
/// </summary>
public sealed class SessionPrimaryActionPageTests
{
    [Theory]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.Light)]
    public void Session_gives_primary_to_the_first_unready_rows_one_button_and_to_Start_translating_only_once_all_rows_are_ready(
        ThemeChoice theme)
    {
        using var app = new AppRig(withCable: true);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Local.SetReady(false);
        var mic = app.Edge.AddMicrophone("mic-1", "USB Microphone");
        var hp = app.Edge.AddHeadphones("hp-1", "USB Headphones");
        app.Edge.SetDefault(EndpointFlow.Capture, mic);
        app.Edge.SetDefault(EndpointFlow.Render, hp);
        app.PageLoaded();
        app.Settle();

        var freshView = app.View.ToJsonString();
        var modelsAbsent = """{"type":"local-models","ready":false,"downloading":false,"removing":false,"arrivedBytes":null,"totalBytes":5200000000,"keptBytes":0,"failure":null,"runningOn":null}""";
        var modelsDownloading = """{"type":"local-models","ready":false,"downloading":true,"removing":false,"arrivedBytes":1200000000,"totalBytes":5200000000,"keptBytes":0,"failure":null,"runningOn":null}""";

        // Step 2: Engine becomes ready; devices (both defaults usable) and profile still unready.
        app.Local.SetReady(true);
        app.Settle();
        var engineReady = app.View.ToJsonString();
        var modelsReady = """{"type":"local-models","ready":true,"downloading":false,"removing":false,"arrivedBytes":null,"totalBytes":5200000000,"keptBytes":5200000000,"failure":null,"runningOn":"processor-no-card"}""";

        // Step 3: Microphone chosen (Windows defaults no longer offered), headphones still missing, profile created.
        // Translating lacks nothing so Start translating shows, while the devices row is still unready.
        Assert.True(app.Settings.ChooseMicrophone(new DeviceChoice("mic-1", "USB Microphone")).IsSaved);
        var profileId = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(profileId).IsSaved);
        app.Settle();
        Assert.Empty(app.View["outgoing"]!["translatingLacks"]!.AsArray());
        var translatingReadyHeadphonesMissing = app.View.ToJsonString();

        // Step 4: Headphones chosen too -> every row ready!
        Assert.True(app.Settings.ChooseHeadphones(new DeviceChoice("hp-1", "USB Headphones")).IsSaved);
        app.Settle();
        var allReady = app.View.ToJsonString();

        // Step 5: Only cloud key missing (engine-only unready) -> cloud-key arrives before view.
        var cloudUnready = JsonNode.Parse(allReady)!;
        cloudUnready["engine"]!["name"] = "gemini";
        cloudUnready["engine"]!["ready"] = false;
        cloudUnready["outgoing"]!["translatingLacks"] = new JsonArray("engine-not-ready");
        var cloudMissingView = cloudUnready.ToJsonString();
        var cloudKeyMissing = """{"type":"cloud-key","engine":"gemini","stored":false,"checked":false,"lastFour":null,"canChange":true,"feedback":null}""";
        var cloudKeyPresent = """{"type":"cloud-key","engine":"gemini","stored":true,"checked":true,"lastFour":"1234","canChange":true,"feedback":null}""";
        var cloudReady = JsonNode.Parse(allReady)!;
        cloudReady["engine"]!["name"] = "gemini";
        cloudReady["engine"]!["ready"] = true;
        var cloudReadyView = cloudReady.ToJsonString();

        // Step 6: First-run-no-cable where only virtual microphone is unready.
        var noCable = JsonNode.Parse(allReady)!;
        noCable["virtualMicrophone"]!["present"] = false;
        noCable["virtualMicrophone"]!["cableListed"] = false;
        noCable["virtualMicrophone"]!["address"] = "https://vb-audio.com/Cable/";
        noCable["outgoing"]!["translatingLacks"] = new JsonArray("virtual-microphone");
        var onlyCableMissing = noCable.ToJsonString();

        // Step 7: Pass-through while headphones unready -> setup stays visible, #setup-devices is primary, Start hidden.
        var passThroughHeadphonesMissing = JsonNode.Parse(translatingReadyHeadphonesMissing)!;
        passThroughHeadphonesMissing["outgoing"]!["mode"] = "pass-through";
        var passThroughUnreadyView = passThroughHeadphonesMissing.ToJsonString();

        // Step 8: Active headphone test while cable unready -> setup hidden, 0 primary buttons.
        var headphoneTestNoCable = JsonNode.Parse(onlyCableMissing)!;
        headphoneTestNoCable["headphoneTest"]!["active"] = true;
        var headphoneTestView = headphoneTestNoCable.ToJsonString();

        // Step 9: Translating active -> 0 primary buttons on Session.
        var translating = JsonNode.Parse(allReady)!;
        translating["outgoing"]!["mode"] = "translating";
        var translatingView = translating.ToJsonString();

        var entry = WindowMessages.Entry(new(1, 3, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(500), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English));
        var withdrawEntry = """{"type":"entry-withdrawn","number":1}""";

        RunAtCssViewport(1280, 800,
        [
            .. app.Sent.Take(1).Select(Deliver),
            Deliver(freshView),
            Deliver(modelsAbsent),
            Inspect(new { expected = new[] { "setup-engine" }, startVisible = false, secondary = new[] { "use-gemini-from-setup" } }),
            // Pressing Download models starts a download; the row stays unready, but nothing there needs the user until it
            // ends, so the primary moves on to the devices while the way to Gemini stays offered.
            Deliver(modelsDownloading),
            Inspect(new { expected = new[] { "use-windows-default-devices" }, startVisible = false, secondary = new[] { "use-gemini-from-setup", "setup-devices" } }),
            // Local models readiness message arrives before follow-up view: primary moves immediately to Devices' first button.
            Deliver(modelsReady),
            Inspect(new { expected = new[] { "use-windows-default-devices" }, startVisible = false, secondary = new[] { "setup-devices" } }),
            // Follow-up view confirms the same single primary on Devices, with #setup-devices kept visible & enabled.
            Deliver(engineReady),
            Inspect(new { expected = new[] { "use-windows-default-devices" }, startVisible = false, secondary = new[] { "setup-devices" } }),
            // Translating ready while headphones still missing -> Start translating shows, NOT primary; #setup-devices is primary.
            Deliver(translatingReadyHeadphonesMissing),
            Inspect(new { expected = new[] { "setup-devices" }, startVisible = true, secondary = new[] { "start-call" } }),
            // Pass-through while headphones unready -> Start hidden, #setup-devices remains the single primary.
            Deliver(passThroughUnreadyView),
            Inspect(new { expected = new[] { "setup-devices" }, startVisible = false, secondary = Array.Empty<string>() }),
            // Cloud engine key missing -> #setup-engine is primary; cloud-key present before view clears it until view enables Start.
            Deliver(cloudMissingView),
            Deliver(cloudKeyMissing),
            Inspect(new { expected = new[] { "setup-engine" }, startVisible = false, secondary = Array.Empty<string>() }),
            Deliver(cloudKeyPresent),
            Inspect(new { expected = Array.Empty<string>(), startVisible = false, secondary = Array.Empty<string>() }),
            Deliver(cloudReadyView),
            Inspect(new { expected = new[] { "start-call" }, startVisible = true, secondary = Array.Empty<string>() }),
            // Only virtual microphone missing -> the private test needs no cable, so Test in headphones leads and
            // #setup-virtual-microphone ("Get VB-CABLE") stays offered beside it.
            Deliver(onlyCableMissing),
            Inspect(new { expected = new[] { "start-headphone-test" }, startVisible = false, secondary = new[] { "setup-virtual-microphone" } }),
            // Active headphone test while cable unready -> setup hidden, 0 primary buttons.
            Deliver(headphoneTestView),
            Inspect(new { expected = Array.Empty<string>(), startVisible = false, secondary = Array.Empty<string>() }),
            // Every row ready, off, empty -> Start translating is the one primary, no setup button is primary.
            Deliver(allReady),
            Inspect(new { expected = new[] { "start-call" }, startVisible = true, secondary = Array.Empty<string>() }),
            // Translating -> 0 primary buttons on Session.
            Deliver(translatingView),
            Inspect(new { expected = Array.Empty<string>(), startVisible = false, secondary = Array.Empty<string>() }),
            // Back to off, an entry arrives -> 0 primary buttons; withdrawing the last entry restores Start translating as primary.
            Deliver(allReady),
            Deliver(entry),
            Inspect(new { expected = Array.Empty<string>(), startVisible = false, secondary = Array.Empty<string>() }),
            Deliver(withdrawEntry),
            Inspect(new { expected = new[] { "start-call" }, startVisible = true, secondary = Array.Empty<string>() }),
        ], """
            function visible(el) {
              return Boolean(el) && !el.closest('[hidden]') && el.getClientRects().length > 0;
            }
            function inspectPage({ expected, startVisible, secondary }) {
              const session = document.getElementById('session-view');
              const side = document.querySelector('.side');
              const primaries = [...session.querySelectorAll('button.btn-primary'), ...side.querySelectorAll('button.btn-primary')]
                .filter(visible)
                .map(b => b.id);
              if (JSON.stringify(primaries) !== JSON.stringify(expected)) {
                throw new Error('Expected Session primary buttons ' + JSON.stringify(expected) + ', found ' + JSON.stringify(primaries));
              }
              const startCall = document.getElementById('start-call');
              if (visible(startCall) !== startVisible) {
                throw new Error('Expected #start-call visible=' + startVisible + ', got ' + visible(startCall));
              }
              for (const id of secondary) {
                const btn = document.getElementById(id);
                if (!visible(btn) || btn.disabled || btn.classList.contains('btn-primary')) {
                  throw new Error('Secondary action #' + id + ' must stay visible, enabled, and non-primary');
                }
              }
              if (expected.length === 1 && expected[0] === 'start-call') {
                const leftover = [...document.querySelectorAll('#session-readiness button.btn-primary')];
                if (leftover.length > 0) throw new Error('Setup buttons kept btn-primary when all rows are ready');
              }
            }
            """);
    }
}
