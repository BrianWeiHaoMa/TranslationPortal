using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Engine language guards operated with real pointer and key input in headless Edge: the engine-failure banner offers
/// <c>Switch to &lt;engine&gt;</c> only when that ready engine covers every active or pending route's required languages
/// (keeping Engines' own Select unrestricted under G1 and G4), and Session's setup leads with an Outgoing language
/// mismatch without starting a local model download even while local models are not downloaded (G4, G16, G19, G21, G24, G25).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineLanguageGuardsPageTests
{
    private const long MiB = 1 << 20;

    private static string FailedOnGemini(int number) => WindowMessages.Entry(new TranscriptEntry(
        number, 3, Direction.Outgoing, "안녕하세요", null, UtteranceOutcome.Failed,
        new StepFailure(FailureCause.ProviderUnreachable, "Gemini could not be reached."), Engine: EngineName.Gemini));

    private static string LocalReadyMessage() =>
        WindowMessages.LocalModels(new LocalModelsState(true, true, 4 * MiB, null, null), removing: false);

    private static string GeminiKeyStoredMessage() =>
        EngineMessages.CloudKey(EngineName.Gemini, GeminiKeyStatus.Saved("synthetic-guard-key-8901", true), false, null);

    private static (AppRig App, string JaEnProfileId, string KoEnProfileId, string EnKoProfileId, string KoJaProfileId) MakeFallbackRig()
    {
        var gemini = new ScriptedGeminiEngine();
        gemini.SetReady(true);
        var app = new AppRig(gemini: gemini);
        try
        {
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            var callAppChoice = new CallAppChoice(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
            app.Edge.AddProcess(20, 0, 200, callAppChoice.Path, callAppChoice.ProductName, callAppChoice.CompanyName, format: DirectionsRig.Mono16k);
            Assert.True(app.Settings.ChooseCallApp(callAppChoice).IsSaved);
            var jaEn = app.Settings.Current.SelectedProfileId!;
            var koEn = app.Settings.CreateProfile("Korean Outgoing", Language.Korean, Language.English, "").ProfileId!;
            var enKo = app.Settings.CreateProfile("Korean Call", Language.English, Language.Korean, "").ProfileId!;
            var koJa = app.Settings.CreateProfile("Korean User Japanese Call", Language.Korean, Language.Japanese, "").ProfileId!;
            app.PageLoaded();
            app.PageChoosesEngine(EngineName.Gemini, 900);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
            app.Settle();
            return (app, jaEn, koEn, enKo, koJa);
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static async Task<ScriptedPreparation?> PrepareKoreanScenarioAsync(
        AppRig app, string scenario, string jaEn, string koEn, string enKo)
    {
        switch (scenario)
        {
            case "active-outgoing":
                Assert.True(app.Settings.SelectProfile(koEn).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsks("translating", 901)["accepted"]!);
                return null;
            case "pending-outgoing":
                Assert.True(app.Settings.SelectProfile(koEn).IsSaved);
                app.Settle();
                var pendingOutgoing = app.Gemini.HoldPreparation();
                Assert.True((bool)app.PageAsks("translating", 901)["accepted"]!);
                await pendingOutgoing.Entered.WaitAsync(EventWait.Limit);
                Assert.True((bool)app.View["outgoing"]!["translatingPending"]!);
                return pendingOutgoing;
            case "active-headphone-test":
                Assert.True(app.Settings.SelectProfile(koEn).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsks(901, Intent.StartHeadphoneTestName)["accepted"]!);
                return null;
            case "pending-headphone-test":
                Assert.True(app.Settings.SelectProfile(koEn).IsSaved);
                app.Settle();
                var pendingTest = app.Gemini.HoldPreparation();
                Assert.True((bool)app.PageAsks(901, Intent.StartHeadphoneTestName)["accepted"]!);
                await pendingTest.Entered.WaitAsync(EventWait.Limit);
                Assert.True((bool)app.View["headphoneTest"]!["active"]!);
                Assert.False((bool)app.View["headphoneTest"]!["awaitingHold"]!);
                return pendingTest;
            case "active-separate-incoming":
                Assert.True(app.Settings.SelectProfile(jaEn).IsSaved);
                Assert.True(app.Settings.SelectIncomingProfile(koEn).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsksIncoming("on", 901)["accepted"]!);
                return null;
            case "pending-separate-incoming":
                Assert.True(app.Settings.SelectProfile(jaEn).IsSaved);
                Assert.True(app.Settings.SelectIncomingProfile(koEn).IsSaved);
                app.Settle();
                var pendingIncoming = app.Gemini.HoldPreparation();
                Assert.True((bool)app.PageAsksIncoming("on", 901)["accepted"]!);
                await pendingIncoming.Entered.WaitAsync(EventWait.Limit);
                Assert.True((bool)app.View["incoming"]!["pending"]!);
                return pendingIncoming;
            case "active-listening-korean-call":
                Assert.True(app.Settings.SelectProfile(jaEn).IsSaved);
                Assert.True(app.Settings.SelectIncomingProfile(enKo).IsSaved);
                Assert.True(app.Settings.SetListening(true).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsks("pass-through", 901)["accepted"]!);
                app.WaitForView(view => (bool)view["incoming"]!["listeningActive"]!);
                return null;
            case "pending-listening-korean-call":
                Assert.True(app.Settings.SelectProfile(jaEn).IsSaved);
                Assert.True(app.Settings.SelectIncomingProfile(enKo).IsSaved);
                app.Settle();
                Assert.True((bool)app.PageAsks("pass-through", 901)["accepted"]!);
                var pendingListening = app.Gemini.HoldPreparation();
                Assert.True(app.Settings.SetListening(true).IsSaved);
                app.Settle();
                await pendingListening.Entered.WaitAsync(EventWait.Limit);
                Assert.True((bool)app.View["incoming"]!["listeningPending"]!);
                return pendingListening;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }
    }

    private static void DeliverNew(AppRig app, PointerSession page, ref int cursor)
    {
        var messages = app.Sent;
        for (; cursor < messages.Count; cursor++)
        {
            page.Deliver(messages[cursor]);
        }
    }

    private static void AssertSwitchHidden(PointerSession page)
    {
        Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"));
        Assert.True(page.Evaluate<bool>("document.getElementById('engine-fallback-switch').hidden"));
        Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback-fix').hidden"));
        Assert.Equal("Open Engines", page.TextOf("engine-fallback-fix"));
        Assert.DoesNotContain("Switching clears conversation memory", page.TextOf("engine-fallback"), StringComparison.Ordinal);
    }

    private static void AssertSwitchOfferedAndExecutes(PointerSession page)
    {
        Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"));
        Assert.False(page.Evaluate<bool>("document.getElementById('engine-fallback-switch').hidden"));
        Assert.Equal("Switch to Local engine", page.TextOf("engine-fallback-switch"));
        Assert.Contains("Switching clears conversation memory", page.TextOf("engine-fallback"), StringComparison.Ordinal);
        var before = page.Intents().Length;
        page.ClickId("engine-fallback-switch");
        var posted = page.Intents().Skip(before).ToArray();
        var intent = JsonNode.Parse(Assert.Single(posted))!;
        Assert.Equal("choose-engine", (string?)intent["name"]);
        Assert.Equal("local", (string?)intent["arguments"]!["engine"]);
    }

    [Theory]
    [InlineData("active-outgoing")]
    [InlineData("pending-outgoing")]
    [InlineData("active-headphone-test")]
    [InlineData("pending-headphone-test")]
    [InlineData("active-separate-incoming")]
    [InlineData("pending-separate-incoming")]
    [InlineData("active-listening-korean-call")]
    [InlineData("pending-listening-korean-call")]
    public async Task Engine_failure_banner_hides_Switch_to_Local_when_any_active_or_pending_route_needs_Korean_while_Engines_stays_open(
        string scenario)
    {
        var (app, jaEn, koEn, enKo, _) = MakeFallbackRig();
        using (app)
        {
            ScriptedPreparation? held = null;
            try
            {
                held = await PrepareKoreanScenarioAsync(app, scenario, jaEn, koEn, enKo);
                app.Settle();
                PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(GeminiKeyStoredMessage()), Deliver(LocalReadyMessage()),
                    Deliver(app.View.ToJsonString()), Deliver(FailedOnGemini(1))];

                OperateAtCssViewport(1280, 800, steps, "", page =>
                {
                    AssertSwitchHidden(page);

                    // Clicking Open Engines opens Engines where explicit engine selection stays unrestricted (G1, G4).
                    page.ClickId("engine-fallback-fix");
                    Assert.Equal("engines-view", page.Evaluate<string>("document.querySelector('[data-panel]:not([hidden])')?.dataset.panel ?? ''"));
                    page.ClickId("local-engine-row");
                    Assert.False(page.Evaluate<bool>("document.getElementById('select-local').hidden"));
                    var before = page.Intents().Length;
                    page.ClickId("select-local");
                    var intent = JsonNode.Parse(Assert.Single(page.Intents().Skip(before)))!;
                    Assert.Equal("choose-engine", (string?)intent["name"]);
                    Assert.Equal("local", (string?)intent["arguments"]!["engine"]);
                    return true;
                });
            }
            finally
            {
                held?.Finish();
                held?.Dispose();
            }
        }
    }

    [Theory]
    [InlineData("outgoing-ja-en")]
    [InlineData("listening-only-ko-user-ja-call")]
    [InlineData("listening-pending-ko-user-ja-call")]
    public async Task Engine_failure_banner_offers_and_executes_Switch_to_Local_for_Japanese_and_Listening_with_Japanese_call_language(
        string scenario)
    {
        var (app, jaEn, _, _, koJa) = MakeFallbackRig();
        using (app)
        {
            ScriptedPreparation? held = null;
            try
            {
                switch (scenario)
                {
                    case "outgoing-ja-en":
                        Assert.True(app.Settings.SelectProfile(jaEn).IsSaved);
                        app.Settle();
                        Assert.True((bool)app.PageAsks("translating", 901)["accepted"]!);
                        break;
                    case "listening-only-ko-user-ja-call":
                        // Single profile with Korean userLanguage and Japanese callLanguage: Outgoing & Incoming off,
                        // Listening active needs only callLanguage (ja) under G25, which Local offers.
                        Assert.True(app.Settings.SelectProfile(koJa).IsSaved);
                        Assert.True(app.Settings.SetListening(true).IsSaved);
                        app.Settle();
                        Assert.True((bool)app.PageAsks("pass-through", 901)["accepted"]!);
                        Assert.True((bool)app.PageAsks("off", 902)["accepted"]!);
                        app.WaitForView(view => (bool)view["incoming"]!["listeningActive"]!);
                        break;
                    case "listening-pending-ko-user-ja-call":
                        Assert.True(app.Settings.SelectProfile(koJa).IsSaved);
                        app.Settle();
                        Assert.True((bool)app.PageAsks("pass-through", 901)["accepted"]!);
                        Assert.True((bool)app.PageAsks("off", 902)["accepted"]!);
                        held = app.Gemini.HoldPreparation();
                        Assert.True(app.Settings.SetListening(true).IsSaved);
                        app.Settle();
                        await held.Entered.WaitAsync(EventWait.Limit);
                        Assert.True((bool)app.View["incoming"]!["listeningPending"]!);
                        break;
                }

                app.Settle();
                PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(GeminiKeyStoredMessage()), Deliver(LocalReadyMessage()),
                    Deliver(app.View.ToJsonString()), Deliver(FailedOnGemini(1))];

                OperateAtCssViewport(800, 580, steps, "", page =>
                {
                    AssertSwitchOfferedAndExecutes(page);
                    return true;
                });
            }
            finally
            {
                held?.Finish();
                held?.Dispose();
            }
        }
    }

    [Theory]
    [InlineData(1280, 800, false, false)]
    [InlineData(800, 580, false, true)]
    [InlineData(1280, 800, true, false)]
    public void Session_setup_leads_with_Outgoing_language_mismatch_over_unready_local_download_without_starting_download(
        int width, int height, bool geminiReady, bool useKeyboard)
    {
        var source = new ScriptedModelSource(0, ("recognition.bin", 3 * (int)MiB), (StandardModel, (int)MiB), (HighQualityModel, 2_621_440), ("voice.onnx", (int)MiB));
        var gemini = new ScriptedGeminiEngine();
        if (geminiReady)
        {
            gemini.SetReady(true);
        }

        using var app = new AppRig(
            openLocalModels: path => OpenTwoSets(path, source),
            scriptedCloud: true,
            gemini: gemini,
            graphics: StandInGraphics.Nvidia(16 * 1024));
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var jaEn = app.Settings.Current.SelectedProfileId!;
        var koEn = app.Settings.CreateProfile("Korean", Language.Korean, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(koEn).IsSaved);
        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var keyMessage = EngineMessages.CloudKey(
            EngineName.Gemini,
            geminiReady ? GeminiKeyStatus.Saved("synthetic-setup-key-1234", true) : default,
            false,
            null);

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(keyMessage)], "", page =>
        {
            Assert.Equal("Local engine lacks Korean · Gemini offers it", page.TextOf("setup-engine-state"));
            Assert.Equal("Engines", page.TextOf("setup-engine"));
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine').classList.contains('btn-primary')"));
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine-note').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine-choice').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('choose-model-set-from-setup').hidden"));
            Assert.True(page.Evaluate<bool>("document.getElementById('use-gemini-from-setup').hidden"));

            var intentsBefore = page.Intents().Length;
            if (useKeyboard)
            {
                page.Evaluate<bool>("(document.getElementById('setup-engine').focus(), true)");
                page.KeyWithText("Enter", 13, "\r");
            }
            else
            {
                page.ClickId("setup-engine");
            }

            // Operating the leading setup button navigates to Gemini's remedy without starting a model download (G4, G21).
            Assert.Equal(intentsBefore, page.Intents().Length);
            Assert.Equal("engines-view", page.Evaluate<string>("document.querySelector('[data-panel]:not([hidden])')?.dataset.panel ?? ''"));
            Assert.Equal(geminiReady ? "select-gemini" : "gemini-key", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Returning to Session with a Japanese-English profile restores the local model download button.
            page.ClickId("nav-session");
            Assert.True(app.Settings.SelectProfile(jaEn).IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);
            Assert.StartsWith("Download ", page.TextOf("setup-engine"), StringComparison.Ordinal);
            Assert.False(page.Evaluate<bool>("document.getElementById('use-gemini-from-setup').hidden"));
            return true;
        });
    }
}
