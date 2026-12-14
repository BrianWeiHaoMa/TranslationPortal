using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A first run reaches the private headphone test as soon as it can run, before VB-CABLE (G21, G29): the setup strip
/// offers it and Session leads with it while the cable's own button stays offered; once VB-CABLE arrives, the call app's
/// steps stay beside Start until a first call, not on a run that was ready from the start (N1, G20). Session's Engine row
/// says what each engine means in the host's words beside each model set's size, recommendation and hardware, and its main
/// button moves past a running download (G1, G2, G3, L5, P5); Gemini's key form opens the host's key page in the user's
/// browser (G3, R3). Operated with real pointer and keys in headless Edge over the composed app.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class FirstRunTestAndEngineChoicePageTests
{
    private const string Helpers = """
        window.tpFirstRun = {
          shown(id) {
            const el = document.getElementById(id);
            return Boolean(el) && !el.closest('[hidden]') && el.getClientRects().length > 0;
          },
          primaries() {
            return [...document.querySelectorAll('#session-view button.btn-primary, .side button.btn-primary, #setup-return button.btn-primary')]
              .filter(b => !b.closest('[hidden]') && b.getClientRects().length > 0).map(b => b.id);
          },
          // Whole inside the window, words uncut, and the element itself under a pointer at its middle.
          fits(id) {
            const el = document.getElementById(id);
            el.scrollIntoView({ block: 'nearest' });
            const r = el.getBoundingClientRect();
            if (r.left < -0.5 || r.top < -0.5 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5) return id + ' outside the window';
            if (el.scrollWidth > el.clientWidth + 1 || el.scrollHeight > el.clientHeight + 1) return id + ' cuts its words';
            const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            if (!hit || !el.contains(hit)) return id + ' covered by ' + (hit?.id || hit?.className || 'nothing');
            const main = document.querySelector('main');
            if (main.scrollWidth > main.clientWidth + 1) return 'the window scrolls sideways';
            return 'ok';
          },
          panel() {
            return document.querySelector('[data-panel]:not([hidden])')?.dataset.panel ?? '';
          },
          asked(name) {
            return window.standInPosted.filter(m => { const p = JSON.parse(m); return p.type === 'intent' && p.name === name; });
          },
        };
        """;

    public static TheoryData<int, int, ThemeChoice> Sizes => new()
    {
        { 1280, 800, ThemeChoice.Light },
        { 800, 580, ThemeChoice.Dark },
        { 533, 387, ThemeChoice.Light },
        { 1280, 800, ThemeChoice.Dark },
        { 800, 580, ThemeChoice.Light },
        { 533, 387, ThemeChoice.Dark },
    };

    private static void Fits(PointerSession page, params string[] ids)
    {
        foreach (var id in ids)
        {
            Assert.Equal("ok", page.Evaluate<string>($"tpFirstRun.fits('{id}')"));
        }
    }

    // The host's handling of `intent`, and everything it sent meanwhile, its answer included, handed to the page.
    private static void HostAnswers(AppRig app, PointerSession page, string intent)
    {
        var sentBefore = app.Sent.Count;
        app.PageSays(intent);
        foreach (var message in app.Sent.Skip(sentBefore).ToArray())
        {
            page.Deliver(message);
        }
    }

    // One sentence voiced in the test, from the hold of push-to-talk to its clip played once the page acknowledged it.
    private static void VoiceOneTestSentence(AppRig app, PointerSession page)
    {
        app.WaitForView(view => (bool?)view["headphoneTest"]!["awaitingHold"] == true);
        page.Deliver(app.View.ToJsonString());
        app.Hold();
        app.Steps.EndRecognize("こんにちは");
        app.Steps.EndTranslate("Hello");
        app.Steps.EndSynthesize();
        app.Settle();
        page.Deliver(app.Entry(1).ToJsonString());
        Assert.True(page.Evaluate<bool>("tpFirstRun.shown('entry-1')"));
        Assert.Contains("Hello", page.TextOf("entry-1"), StringComparison.Ordinal);
        app.PageSays(page.Evaluate<string[]>("window.standInPosted").Last(m => (string?)JsonNode.Parse(m)!["type"] == "acknowledged"));
        app.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        page.Deliver(app.Entry(1).ToJsonString());
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void With_only_the_cable_left_the_setup_strip_offers_the_private_test_and_it_reaches_a_voiced_test(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig(withCable: false);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        var devicesMissing = app.View.ToJsonString();
        app.MakeHeadphonesPresent();
        app.Settle();
        var cableMissing = app.View.ToJsonString();
        var passThrough = JsonNode.Parse(cableMissing)!;
        passThrough["outgoing"]!["mode"] = "pass-through";

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(devicesMissing)], Helpers, page =>
        {
            page.ClickId("setup-devices");
            page.Deliver(cableMissing);
            Assert.Contains("Microphone & headphones ready", page.TextOf("setup-return-done"), StringComparison.Ordinal);
            Assert.Equal("Ready to try · only you will hear it", page.TextOf("setup-return-try-note"));
            Assert.Equal("Try in headphones", page.TextOf("setup-return-try"));
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('setup-return-try-note')"));
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-return-next')"));
            Assert.Equal(["setup-return-try"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Fits(page, "setup-return-try", "setup-return-session", "setup-return-try-note");

            // Where the host would refuse the test (Outgoing not Off), the strip does not offer it.
            page.Deliver(passThrough.ToJsonString());
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-return-try')"));
            page.Deliver(cableMissing);
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('setup-return-try')"));

            if (theme == ThemeChoice.Dark)
            {
                page.Evaluate<bool>("(document.getElementById('setup-return-try').focus(), true)");
                page.KeyWithText("Enter", 13, "\r");
            }
            else
            {
                page.ClickId("setup-return-try");
            }

            Assert.Equal(("session-view", "nav-session"), (page.Evaluate<string>("tpFirstRun.panel()"), page.Evaluate<string>("document.activeElement.id")));
            var asked = Assert.Single(page.Evaluate<string[]>("tpFirstRun.asked('start-headphone-test')"));
            Assert.Empty(page.Evaluate<string[]>("tpFirstRun.asked('outgoing-mode')"));
            HostAnswers(app, page, asked);
            VoiceOneTestSentence(app, page);
            return true;
        });
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Session_leads_with_the_private_test_then_keeps_the_call_app_steps_beside_Start_until_a_first_call(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig(withCable: false);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Helpers, page =>
        {
            Assert.Equal(["start-headphone-test"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Assert.Equal("Only you will hear this. You can set up the call app afterward.", page.TextOf("start-headphone-test-note"));
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('start-headphone-test-note')"));
            Assert.Equal("Get VB-CABLE", page.TextOf("setup-virtual-microphone"));
            Assert.False(page.Evaluate<bool>("document.getElementById('setup-virtual-microphone').disabled"));
            Fits(page, "setup-virtual-microphone", "start-headphone-test", "start-headphone-test-note");

            // A second press before the host answers asks nothing more.
            page.ClickId("start-headphone-test");
            page.ClickId("start-headphone-test");
            var asked = Assert.Single(page.Evaluate<string[]>("tpFirstRun.asked('start-headphone-test')"));
            HostAnswers(app, page, asked);
            VoiceOneTestSentence(app, page);
            page.ClickId("headphone-test-switch");
            HostAnswers(app, page, page.Intents()[^1]);
            Assert.Equal(["setup-virtual-microphone"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            // The transcript head's switch starts another test through the same one request at a time.
            page.ClickId("headphone-test-switch");
            page.ClickId("headphone-test-switch");
            Assert.Equal(2, page.Evaluate<string[]>("tpFirstRun.asked('start-headphone-test')").Length);
            HostAnswers(app, page, page.Intents()[^1]);
            page.ClickId("headphone-test-switch");
            HostAnswers(app, page, page.Intents()[^1]);
            Assert.Equal("stop-headphone-test", (string?)JsonNode.Parse(page.Intents()[^1])!["name"]);
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-call-app')"));

            // VB-CABLE arrives: Start leads, and the one step left, in the call app, stays beside it.
            app.Edge.AddVirtualCable();
            app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
            page.Deliver(app.View.ToJsonString());
            Assert.Equal(["start-call"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Assert.Equal("Set up call app", page.TextOf("setup-call-app"));
            Assert.True(page.Evaluate<bool>("document.getElementById('session-entries-start').contains(document.getElementById('setup-call-app'))"));
            Fits(page, "start-call", "setup-call-app");
            page.Evaluate<bool>("(document.getElementById('setup-call-app').focus(), true)");
            page.Deliver(app.View.ToJsonString());
            Assert.Equal("setup-call-app", page.Evaluate<string>("document.activeElement.id"));
            page.KeyWithText("Enter", 13, "\r");
            Assert.Equal(("audio-devices-view", "virtual-microphone-heading"),
                (page.Evaluate<string>("tpFirstRun.panel()"), page.Evaluate<string>("document.activeElement.id")));
            page.ClickId("nav-session");

            // Withdrawn back to empty, it stays beside Start; a first call entry retires it, and Clear does not bring it back.
            page.Deliver(TranscriptClearMessages.Cleared([1]));
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('setup-call-app') && tpFirstRun.shown('start-call')"));
            Fits(page, "setup-call-app");
            page.Deliver(WindowMessages.Entry(new(2, 3, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
                TimeSpan.FromMilliseconds(500), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English)));
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-call-app')"));
            page.Deliver(TranscriptClearMessages.Cleared([2]));
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('start-call')"));
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-call-app')"));
            Assert.Equal(["start-call"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(533, 387)]
    public void A_run_ready_from_the_start_leads_with_Start_translating_and_no_call_app_steps(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Settle();
        // What the page hears from its load on: the rig also keeps what it sent while the devices were being set up.
        var loadedAt = app.Sent.Count;
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(width, height, [.. app.Sent.Skip(loadedAt).Select(Deliver)], Helpers, page =>
        {
            Assert.Equal(["start-call"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-call-app')"));
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('start-headphone-test-note')"));
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('start-headphone-test')"));
            Fits(page, "start-call", "start-headphone-test");
            return true;
        });
    }

    private const long MiB = 1 << 20;

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void Sessions_engine_row_says_what_each_engine_means_and_its_main_button_passes_a_running_download(int width, int height, ThemeChoice theme)
    {
        var source = new ScriptedModelSource(0, ("recognition.bin", 3 * (int)MiB), (StandardModel, (int)MiB), (HighQualityModel, 2_621_440), ("voice.onnx", (int)MiB));
        using var app = new AppRig(openLocalModels: path => OpenTwoSets(path, source), graphics: StandInGraphics.Nvidia(8 * 1024));
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        app.PageLoaded();
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        Assert.True(Ask(app, "choose-local-model-set", 901, """{"set":"high-quality"}"""));
        app.Settle();
        var devicesAndProfileMissing = app.View.ToJsonString();
        var models = Latest(app);
        var downloading = models.DeepClone().AsObject();
        downloading["downloadingSet"] = "high-quality";
        downloading["download"] = new JsonObject { ["set"] = "high-quality", ["outcome"] = null };
        SetIn(downloading, "high-quality")["arrivedBytes"] = 2 * MiB;
        var otherDownloading = models.DeepClone().AsObject();
        otherDownloading["downloadingSet"] = "standard";
        otherDownloading["download"] = new JsonObject { ["set"] = "standard", ["outcome"] = null };
        SetIn(otherDownloading, "standard")["arrivedBytes"] = 2 * MiB;
        app.MakeHeadphonesPresent();
        app.Settle();
        var profileMissing = app.View.ToJsonString();
        var profileId = app.Settings.CreateProfile("Call", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(profileId).IsSaved);
        app.Settle();
        var onlyEngineMissing = app.View.ToJsonString();
        var engines = app.View["engines"]!.AsArray();
        var local = EngineRegistry.Describe(EngineName.Local);
        var gemini = EngineRegistry.Describe(EngineName.Gemini);
        var geminiLanguages = engines.Single(engine => (string?)engine!["name"] == "gemini")!["languages"]!.AsArray().Count;

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(devicesAndProfileMissing), Deliver(models.ToJsonString())], Helpers, page =>
        {
            var said = page.Evaluate<string[]>("[...document.querySelectorAll('#setup-engine-choice li')].filter(li => li.getClientRects().length).map(li => li.textContent)");
            Assert.Equal(2, said.Length);
            // Lines of text under the row's words, each engine's name starting its own line.
            Assert.Equal("block|none|block|none", page.Evaluate<string>(
                "[...document.querySelectorAll('#setup-engine-choice li')].map(li => getComputedStyle(li).display + '|' + getComputedStyle(li).borderTopStyle).join('|')"));
            Assert.StartsWith(local.Label + " (Local) ", said[0], StringComparison.Ordinal);
            foreach (var words in new[] { "English", local.Rows.PrivacyInBrief, local.Rows.CostInBrief, local.Rows.GetReady })
            {
                Assert.Contains(words, said[0], StringComparison.Ordinal);
            }

            Assert.StartsWith(gemini.Label + " (Cloud) ", said[1], StringComparison.Ordinal);
            foreach (var words in new[] { geminiLanguages + " languages", gemini.Rows.PrivacyInBrief, gemini.Rows.CostInBrief, gemini.Rows.GetReady })
            {
                Assert.Contains(words, said[1], StringComparison.Ordinal);
            }

            // Both sets' sizes, the recommended one named, and the chosen set's reference hardware, before a download (G2, L5, P5).
            Assert.StartsWith("High quality · Not downloaded · 6.5 MB download", page.TextOf("setup-engine-state"), StringComparison.Ordinal);
            var note = page.TextOf("setup-engine-note");
            Assert.Contains("GeForce RTX 4080", note, StringComparison.Ordinal);
            Assert.Contains("Also offered: Standard (recommended) · 5.0 MB.", note, StringComparison.Ordinal);
            Assert.Equal(["setup-engine"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Fits(page, "setup-engine-choice", "setup-engine", "use-gemini-from-setup");

            // The download starts: the engine stays unready, the choice gives way, and the main button moves to what can be done.
            page.ClickId("setup-engine");
            Assert.Single(page.Evaluate<string[]>("tpFirstRun.asked('download-local-models')"));
            page.Deliver(downloading.ToJsonString());
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('setup-engine-choice')"));
            Assert.Equal(["setup-devices"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Assert.False(page.Evaluate<bool>($"setupLines({devicesAndProfileMissing}).find(line => line.id === 'engine').ready"));
            page.Deliver(profileMissing);
            Assert.Equal(["setup-profile"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            Fits(page, "setup-profile");
            page.Deliver(onlyEngineMissing);
            Assert.Empty(page.Evaluate<string[]>("tpFirstRun.primaries()"));

            // Cancelled or failed, the download needs the user again.
            page.Deliver(models.ToJsonString());
            Assert.Equal(["setup-engine"], page.Evaluate<string[]>("tpFirstRun.primaries()"));

            // The other set downloading readies the engine too, once verified: nothing on the row needs the user meanwhile.
            page.Deliver(devicesAndProfileMissing);
            page.Deliver(otherDownloading.ToJsonString());
            Assert.Equal(["setup-devices"], page.Evaluate<string[]>("tpFirstRun.primaries()"));
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Geminis_key_form_opens_the_hosts_key_page_in_the_browser_without_sending_the_typed_key_or_growing_Engines(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
        var address = (string?)app.View["engines"]!.AsArray().Single(engine => (string?)engine!["name"] == "gemini")!["provider"]!["keyAddress"];
        Assert.Equal("https://aistudio.google.com/apikey", address);
        var noKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);
        var storedKey = EngineMessages.CloudKey(EngineName.Gemini, new(true, true, "wxyz"), false, null);

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(noKey)], Helpers, page =>
        {
            page.ClickId("nav-engines");
            page.ClickId("gemini-engine-row");
            Assert.Equal("Open Google AI Studio", page.TextOf("open-gemini-key-page"));
            Assert.Equal("button", page.Evaluate<string>("document.getElementById('open-gemini-key-page').type"));
            Fits(page, "open-gemini-key-page", "save-gemini-key");
            // The button adds no height to Engines: the detail measures the same with it taken out.
            var heights = page.Evaluate<double[]>("""
                (() => {
                  const button = document.getElementById('open-gemini-key-page');
                  const pane = document.querySelector('#engines-view > .page');
                  const measure = () => [pane.scrollHeight, document.getElementById('gemini-engine-card').getBoundingClientRect().height];
                  const shown = measure();
                  button.hidden = true;
                  const without = measure();
                  button.hidden = false;
                  return [...shown, ...without];
                })()
                """);
            Assert.Equal((heights[2], heights[3]), (heights[0], heights[1]));

            page.ClickId("gemini-key");
            page.TypeText("typed-key-1234");
            page.Evaluate<bool>("(window.tpOpened = [], window.open = (...args) => { window.tpOpened.push(args); return null; }, true)");
            var before = page.Intents().Length;
            page.ClickId("open-gemini-key-page");
            Assert.Equal($"[[\"{address}\",\"_blank\",\"noopener\"]]", page.Evaluate<string>("JSON.stringify(window.tpOpened)"));
            Assert.Equal(before, page.Intents().Length);
            Assert.Equal("typed-key-1234", page.Evaluate<string>("document.getElementById('gemini-key').value"));
            Assert.Equal("engines-view", page.Evaluate<string>("tpFirstRun.panel()"));

            // With a key stored it shows only while the replacement form is open.
            page.Deliver(storedKey);
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('open-gemini-key-page')"));
            page.ClickId("replace-gemini-key");
            Assert.True(page.Evaluate<bool>("tpFirstRun.shown('open-gemini-key-page')"));
            Fits(page, "open-gemini-key-page");
            page.ClickId("cancel-gemini-key-replacement");
            Assert.False(page.Evaluate<bool>("tpFirstRun.shown('open-gemini-key-page')"));
            return true;
        });
    }
}
