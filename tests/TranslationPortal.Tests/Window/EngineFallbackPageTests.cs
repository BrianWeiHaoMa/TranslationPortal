using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The banner when utterances on the engine in effect keep failing for the engine's own reasons: counted by each entry's
/// stamped engine, raised whether or not another engine is ready, naming that engine and the cause, leading to the
/// nearest fix and offering the other engine when it is ready, never acted on without the user's click (G1, G18, G19,
/// G21, G24); and the toast when a download this page saw running finishes elsewhere.
/// </summary>
public sealed class EngineFallbackPageTests
{
    private const string Banner = "engine-fallback";
    private const long Total = 4 * 1024 * 1024;

    private static readonly string LocalReady = WindowMessages.LocalModels(new LocalModelsState(true, true, Total, null, null), removing: false);
    private static readonly string LocalNotDownloaded = WindowMessages.LocalModels(new LocalModelsState(false, false, Total, null, null), removing: false);
    private static readonly string KeyStored = EngineMessages.CloudKey(EngineName.Gemini, GeminiKeyStatus.Saved("synthetic-fallback-key-K2L3", true), false, null);
    private static readonly string NoKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);

    private static string View(AppRig rig, string engine, string? saved = null)
    {
        var view = rig.View.DeepClone().AsObject();
        var shown = view["engine"]!.AsObject();
        shown["name"] = engine;
        shown["label"] = engine == "local" ? "Local engine" : "Gemini";
        shown["isLocal"] = engine == "local";
        shown["ready"] = true;
        shown["unreadyReason"] = null;
        shown["savedName"] = saved ?? engine;
        shown["preparingSubject"] = null;
        return view.ToJsonString();
    }

    private static string Failed(int number, EngineName engine, FailureCause cause = FailureCause.ProviderUnreachable, int revision = 3) =>
        Failed(number, engine, new StepFailure(cause, "The step failed."), revision);

    private static string Failed(int number, EngineName engine, StepFailure failure, int revision = 3) =>
        WindowMessages.Entry(new TranscriptEntry(number, revision, Direction.Outgoing, "こんにちは", null, UtteranceOutcome.Failed,
            failure, Engine: engine));

    private static string Voiced(int number, EngineName engine) =>
        WindowMessages.Entry(new TranscriptEntry(number, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(900), Engine: engine));

    private static JsonObject[] Intents(PageRun page) => page.Posted.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == "intent").ToArray();

    private static PageStep[] GeminiInEffect(AppRig rig) =>
        [.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalReady), Deliver(View(rig, "gemini"))];

    [Fact]
    public void Failures_on_the_engine_in_effect_offer_the_ready_other_engine_and_only_a_click_selects_it()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] failing = [.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini)), Deliver(Failed(2, EngineName.Gemini))];

        var offered = Run(failing);
        Assert.False(offered.IsHidden(Banner));
        Assert.False(offered.IsHidden("setbacks"));
        Assert.Equal("Gemini could not be reached · the last 2 utterances were not voiced", offered.TextOf("engine-fallback-title"));
        Assert.Equal("Switch to Local engine", offered.TextOf("engine-fallback-switch"));
        Assert.Contains("clears conversation memory", offered.TextOf(Banner), StringComparison.Ordinal);
        // Offered, never acted on (G1).
        Assert.Empty(Intents(offered));

        var clicked = Run([.. failing, Click("engine-fallback-switch")]);
        var intent = Assert.Single(Intents(clicked));
        Assert.Equal("choose-engine", (string?)intent["name"]);
        Assert.Equal("local", (string?)intent["arguments"]!["engine"]);

        // Local failing offers Gemini when a key is stored.
        var local = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalReady), Deliver(View(rig, "local")),
            Deliver(Failed(1, EngineName.Local, FailureCause.EngineError))]);
        Assert.Equal("Local engine failed · the last utterance was not voiced", local.TextOf("engine-fallback-title"));
        Assert.Equal("Switch to Gemini", local.TextOf("engine-fallback-switch"));
    }

    [Fact]
    public void A_late_failure_stamped_with_the_engine_before_a_switch_offers_nothing()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = Run([.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Local)), Deliver(Failed(2, EngineName.Local, revision: 4))]);
        Assert.True(page.IsHidden(Banner));

        // A switch ends the streak of the engine left behind, even back and forth with nothing said in between.
        var switched = Run([.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini)), Deliver(View(rig, "local")),
            Deliver(View(rig, "gemini"))]);
        Assert.True(switched.IsHidden(Banner));
    }

    [Fact]
    public void The_whole_transcript_shown_again_after_recovery_counts_each_entry_once_and_stays_quiet_after_a_voiced_turn()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        // Revisions of one failed entry count once.
        var revised = Run([.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini, revision: 3)), Deliver(Failed(1, EngineName.Gemini, revision: 4))]);
        Assert.Equal("Gemini could not be reached · the last utterance was not voiced", revised.TextOf("engine-fallback-title"));

        // A recovered page is a fresh page sent the view, then every entry again in number order (the G18 entry).
        PageStep[] failures = [Deliver(Failed(1, EngineName.Gemini)), Deliver(Failed(2, EngineName.Gemini))];
        Assert.False(Run([.. GeminiInEffect(rig), .. failures]).IsHidden(Banner));
        var replayed = Run([.. GeminiInEffect(rig), .. failures, Deliver(Voiced(3, EngineName.Gemini))]);
        Assert.True(replayed.IsHidden(Banner));
    }

    [Fact]
    public void No_speech_neither_starts_nor_resets_a_streak()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var silent = Run([.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini, FailureCause.NoSpeech))]);
        Assert.True(silent.IsHidden(Banner));

        var page = Run([.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini)), Deliver(Failed(2, EngineName.Gemini, FailureCause.NoSpeech)),
            Deliver(Failed(3, EngineName.Gemini, FailureCause.KeyRejected))]);
        Assert.Equal("Gemini rejected the API key · the last 2 utterances were not voiced", page.TextOf("engine-fallback-title"));
    }

    [Fact]
    public void The_switch_goes_when_the_other_engine_stops_being_ready_and_a_dismissal_holds_until_a_later_failure()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] offered = [.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini))];

        // The banner stays with what is left to do; only the switch, and what it would cost, go.
        var unready = Run([.. offered, Deliver(LocalNotDownloaded)]);
        Assert.False(unready.IsHidden(Banner));
        Assert.True(unready.IsHidden("engine-fallback-switch"));
        Assert.Equal("Open Engines", unready.TextOf("engine-fallback-fix"));
        Assert.DoesNotContain("Switching", unready.TextOf(Banner), StringComparison.Ordinal);
        var readyAgain = Run([.. offered, Deliver(LocalNotDownloaded), Deliver(LocalReady)]);
        Assert.Equal("Gemini could not be reached · the last utterance was not voiced", readyAgain.TextOf("engine-fallback-title"));
        Assert.False(readyAgain.IsHidden("engine-fallback-switch"));

        PageStep[] dismissed = [.. offered, Click("engine-fallback-dismiss"), Deliver(Failed(1, EngineName.Gemini, revision: 4))];
        Assert.True(Run(dismissed).IsHidden(Banner));
        var later = Run([.. dismissed, Deliver(Failed(2, EngineName.Gemini))]);
        Assert.False(later.IsHidden(Banner));
        Assert.Empty(Intents(later));

        var recovered = Run([.. offered, Deliver(Voiced(2, EngineName.Gemini))]);
        Assert.True(recovered.IsHidden(Banner));
        Assert.True(Run([.. offered, Deliver(View(rig, "gemini", saved: "local"))]).IsHidden(Banner));
    }

    [Fact]
    public void With_no_other_engine_ready_a_rejected_key_still_raises_the_banner_and_offers_its_replacement()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalNotDownloaded), Deliver(View(rig, "gemini")),
            Deliver(Failed(1, EngineName.Gemini, FailureCause.KeyRejected)), Deliver(Failed(2, EngineName.Gemini, FailureCause.KeyRejected))]);

        Assert.False(page.IsHidden(Banner));
        Assert.Equal("Gemini rejected the API key · the last 2 utterances were not voiced", page.TextOf("engine-fallback-title"));
        Assert.Equal("Replace key", page.TextOf("engine-fallback-fix"));
        Assert.True(page.IsHidden("engine-fallback-switch"));
        Assert.True(page.IsHidden("engine-fallback-note"));
        Assert.Empty(Intents(page));
    }

    [Fact]
    public void The_local_engine_failing_with_no_key_stored_leads_to_Engines_and_selects_nothing()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] failing = [.. rig.Sent.Select(Deliver), Deliver(NoKey), Deliver(LocalReady), Deliver(View(rig, "local")),
            Deliver(Failed(1, EngineName.Local, new StepFailure(FailureCause.EngineError, "The engine stopped with an error.")))];

        var page = Run(failing);
        Assert.False(page.IsHidden(Banner));
        Assert.Equal("Local engine failed · the last utterance was not voiced", page.TextOf("engine-fallback-title"));
        Assert.Equal("The engine stopped with an error.", page.TextOf("engine-fallback-note"));
        Assert.Equal("Open Engines", page.TextOf("engine-fallback-fix"));
        Assert.True(page.IsHidden("engine-fallback-switch"));

        var opened = Run([.. failing, Click("engine-fallback-fix")]);
        Assert.False(opened.IsHidden("engines-view"));
        Assert.True(opened.IsHidden(Banner));
        Assert.Empty(Intents(opened));
    }

    [Fact]
    public void A_rate_limit_says_on_its_row_and_on_the_banner_that_waiting_or_the_quota_is_the_cure()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalNotDownloaded), Deliver(View(rig, "gemini")),
            Deliver(Failed(1, EngineName.Gemini, GeminiSpeech.RateLimited)), Deliver(Failed(2, EngineName.Gemini, GeminiSpeech.RateLimited))]);

        Assert.Contains("Wait a minute, wait for the next day's allowance", GeminiSpeech.RateLimited.Sentence, StringComparison.Ordinal);
        Assert.Equal(GeminiSpeech.RateLimited.Sentence, page.TextOf("entry-2-cause"));
        Assert.Equal("Gemini failed · the last 2 utterances were not voiced", page.TextOf("engine-fallback-title"));
        Assert.Equal(GeminiSpeech.RateLimited.Sentence, page.TextOf("engine-fallback-note"));
        Assert.Empty(Intents(page));

        // Daily quota, short rate limit, payment, access, and service-answer failures each ride on engine error.
        foreach (var failure in new[]
        {
            GeminiSpeech.DailyQuotaReached, GeminiSpeech.ShortRateLimited,
            GeminiSpeech.PaymentRequired, GeminiSpeech.AccessDenied, GeminiSpeech.ServiceError,
        })
        {
            var shown = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalNotDownloaded), Deliver(View(rig, "gemini")),
                Deliver(Failed(1, EngineName.Gemini, failure))]);
            Assert.Equal(failure.Sentence, shown.TextOf("entry-1-cause"));
            Assert.Equal("Gemini failed · the last utterance was not voiced", shown.TextOf("engine-fallback-title"));
            Assert.Equal(failure.Sentence, shown.TextOf("engine-fallback-note"));
        }

        // A model the provider no longer serves says what cures it the same way.
        var retired = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalReady), Deliver(View(rig, "gemini")),
            Deliver(Failed(1, EngineName.Gemini, GeminiSpeech.ModelRetired))]);
        Assert.Equal(GeminiSpeech.ModelRetired.Sentence + " Switching clears conversation memory.", retired.TextOf("engine-fallback-note"));
    }

    [Fact]
    public void Taking_either_act_removes_the_banner_until_a_later_failure()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] offered = [.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini))];

        foreach (var act in new[] { "engine-fallback-fix", "engine-fallback-switch" })
        {
            PageStep[] taken = [.. offered, Click(act)];
            Assert.True(Run(taken).IsHidden(Banner));
            Assert.True(Run([.. taken, Deliver(Failed(1, EngineName.Gemini, revision: 4))]).IsHidden(Banner));
            Assert.False(Run([.. taken, Deliver(Failed(2, EngineName.Gemini))]).IsHidden(Banner));
        }
    }

    [Fact]
    public void Replace_key_clicked_with_a_real_pointer_leaves_the_key_field_in_sight_and_focused_for_a_paste()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] steps = [.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalNotDownloaded), Deliver(View(rig, "gemini")),
            Deliver(Failed(1, EngineName.Gemini, FailureCause.KeyRejected))];

        var (focused, inSight, typed, intents) = OperateAtCssViewport(776, 468, steps, "", page =>
        {
            page.ClickId("engine-fallback-fix");
            var focused = page.Evaluate<string>("document.activeElement?.id ?? ''");
            var inSight = page.Evaluate<bool>("""
                (() => { const box = document.getElementById('gemini-key').getBoundingClientRect();
                  return box.width > 0 && box.top >= 0 && box.left >= 0 && box.bottom <= innerHeight && box.right <= innerWidth; })()
                """);
            page.TypeText("synthetic-pasted-key");
            return (focused, inSight, page.Evaluate<string>("document.getElementById('gemini-key').value"), page.Intents());
        });

        Assert.Equal("gemini-key", focused);
        Assert.True(inSight);
        Assert.Equal("synthetic-pasted-key", typed);
        Assert.Empty(intents);
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void With_its_longest_words_and_both_acts_the_banner_shows_whole_and_each_act_takes_a_real_click(int width, int height, TextSize size)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseTextSize(size).IsSaved);
        rig.PageLoaded();
        PageStep[] unreachable = [.. GeminiInEffect(rig), .. Enumerable.Range(1, 12).Select(number => Deliver(Failed(number, EngineName.Gemini)))];
        PageStep[] rateLimited = [.. GeminiInEffect(rig), .. Enumerable.Range(1, 12).Select(number => Deliver(Failed(number, EngineName.Gemini, GeminiSpeech.RateLimited)))];
        PageStep[] retired = [.. GeminiInEffect(rig), .. Enumerable.Range(1, 12).Select(number => Deliver(Failed(number, EngineName.Gemini, GeminiSpeech.ModelRetired)))];

        foreach (var steps in new[] { unreachable, rateLimited, retired })
        {
            RunAtCssViewport(width, height, [.. steps, NoHorizontalOverflow(), FitsWithoutClipping("#engine-fallback"),
                WithinViewport("engine-fallback-fix"), WithinViewport("engine-fallback-switch"), WithinViewport("engine-fallback-dismiss")]);
        }

        foreach (var steps in new[] { unreachable, rateLimited })
        {
            var opened = OperateAtCssViewport(width, height, steps, "", page =>
            {
                page.ClickId("engine-fallback-fix");
                return (Engines: page.Evaluate<bool>("!document.getElementById('engines-view').hidden"),
                    Banner: page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"), Intents: page.Intents());
            });
            Assert.True(opened.Engines);
            Assert.True(opened.Banner);
            Assert.Empty(opened.Intents);
        }

        foreach (var steps in new[] { rateLimited, retired })
        {
            var switched = OperateAtCssViewport(width, height, steps, "", page =>
            {
                page.ClickId("engine-fallback-switch");
                return page.Intents();
            });
            var intent = JsonNode.Parse(Assert.Single(switched))!;
            Assert.Equal("choose-engine", (string?)intent["name"]);
            Assert.Equal("local", (string?)intent["arguments"]!["engine"]);
        }
    }

    [Fact]
    public void A_download_seen_running_says_when_it_finishes_away_from_Engines_and_models_ready_at_load_say_nothing()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var downloading = WindowMessages.LocalModels(new LocalModelsState(false, true, Total, Total / 3, null), removing: false);
        const string Done = "Local models downloaded · Local engine is ready.";

        Assert.Empty(ToastsShown(Run([InstallPageTimers(), .. rig.Sent.Select(Deliver), Deliver(LocalReady)])));
        Assert.Equal([Done], ToastsShown(Run([InstallPageTimers(), .. rig.Sent.Select(Deliver), Deliver(downloading), Deliver(LocalReady)])));
        Assert.Empty(ToastsShown(Run([InstallPageTimers(), .. rig.Sent.Select(Deliver), Click("nav-engines"), Deliver(downloading), Deliver(LocalReady)])));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_banner_hides_Open_Engines_while_Engines_is_in_sight_and_keeps_Replace_key_there(int width, int height)
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] unreachable = [.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini))];

        var moved = OperateAtCssViewport(width, height, unreachable, "", page =>
        {
            var onSession = (Hidden: page.Evaluate<bool>("document.getElementById('engine-fallback-fix').hidden"),
                Text: page.TextOf("engine-fallback-fix"));
            page.ClickId("nav-engines");
            var onEngines = (BannerHidden: page.Evaluate<bool>("document.getElementById('engine-fallback').hidden"),
                FixHidden: page.Evaluate<bool>("document.getElementById('engine-fallback-fix').hidden"),
                SwitchHidden: page.Evaluate<bool>("document.getElementById('engine-fallback-switch').hidden"));
            page.ClickId("nav-session");
            var backOnSession = (Hidden: page.Evaluate<bool>("document.getElementById('engine-fallback-fix').hidden"),
                Text: page.TextOf("engine-fallback-fix"));
            return (onSession, onEngines, backOnSession);
        });

        Assert.False(moved.onSession.Hidden);
        Assert.Equal("Open Engines", moved.onSession.Text);
        Assert.False(moved.onEngines.BannerHidden);
        Assert.True(moved.onEngines.FixHidden);
        Assert.False(moved.onEngines.SwitchHidden);
        Assert.False(moved.backOnSession.Hidden);
        Assert.Equal("Open Engines", moved.backOnSession.Text);

        // A rejected key's Replace key still acts on Engines itself, opening and focusing the key input.
        PageStep[] rejectedOnEngines = [.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalNotDownloaded),
            Deliver(View(rig, "gemini")), Click("nav-engines"), Deliver(Failed(1, EngineName.Gemini, FailureCause.KeyRejected))];
        var replaced = OperateAtCssViewport(width, height, rejectedOnEngines, "", page =>
        {
            var fixHidden = page.Evaluate<bool>("document.getElementById('engine-fallback-fix').hidden");
            var fixText = page.TextOf("engine-fallback-fix");
            page.ClickId("engine-fallback-fix");
            return (fixHidden, fixText, Focused: page.Evaluate<string>("document.activeElement?.id ?? ''"));
        });

        Assert.False(replaced.fixHidden);
        Assert.Equal("Replace key", replaced.fixText);
        Assert.Equal("gemini-key", replaced.Focused);
    }

    [Fact]
    public void The_switch_is_hidden_when_the_other_engine_lacks_an_active_routes_language_and_offered_when_listening_needs_only_call_language()
    {
        var gemini = new ScriptedGeminiEngine();
        gemini.SetReady(true);
        using var rig = new AppRig(gemini: gemini);
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var koEn = rig.Settings.CreateProfile("Korean", Language.Korean, Language.English, "").ProfileId!;
        var koJa = rig.Settings.CreateProfile("Korean-Japanese", Language.Korean, Language.Japanese, "").ProfileId!;
        rig.PageLoaded();
        rig.PageChoosesEngine(EngineName.Gemini, 900);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");

        Assert.True(rig.Settings.SelectProfile(koEn).IsSaved);
        rig.Settle();
        var activeKorean = rig.View.DeepClone().AsObject();
        activeKorean["outgoing"]!["mode"] = "translating";

        var hidden = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalReady),
            Deliver(activeKorean.ToJsonString()), Deliver(Failed(1, EngineName.Gemini))]);
        Assert.False(hidden.IsHidden(Banner));
        Assert.True(hidden.IsHidden("engine-fallback-switch"));
        Assert.Equal("Open Engines", hidden.TextOf("engine-fallback-fix"));

        Assert.True(rig.Settings.SelectProfile(koJa).IsSaved);
        rig.Settle();
        var listeningJapanese = rig.View.DeepClone().AsObject();
        listeningJapanese["incoming"]!["listeningActive"] = true;

        var offered = Run([.. rig.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalReady),
            Deliver(listeningJapanese.ToJsonString()), Deliver(Failed(1, EngineName.Gemini))]);
        Assert.False(offered.IsHidden(Banner));
        Assert.False(offered.IsHidden("engine-fallback-switch"));
        Assert.Equal("Switch to Local engine", offered.TextOf("engine-fallback-switch"));
    }
}
