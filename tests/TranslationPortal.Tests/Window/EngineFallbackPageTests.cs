using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The offer of the other engine when utterances on the engine in effect keep failing for the engine's own reasons,
/// counted by each entry's stamped engine and never acted on without the user's click (G1, G18, G19, G21), and the toast
/// when a download this page saw running finishes elsewhere.
/// </summary>
public sealed class EngineFallbackPageTests
{
    private const string Banner = "engine-fallback";
    private const long Total = 4 * 1024 * 1024;

    private static readonly string LocalReady = WindowMessages.LocalModels(new LocalModelsState(true, true, Total, null, null), removing: false);
    private static readonly string LocalNotDownloaded = WindowMessages.LocalModels(new LocalModelsState(false, false, Total, null, null), removing: false);
    private static readonly string KeyStored = WindowMessages.GeminiKey(GeminiKeyStatus.Saved("synthetic-fallback-key-K2L3", true), false, null);
    private static readonly string NoKey = WindowMessages.GeminiKey(default, false, null);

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
        WindowMessages.Entry(new TranscriptEntry(number, revision, Direction.Outgoing, "こんにちは", null, UtteranceOutcome.Failed,
            new StepFailure(cause, "The step failed."), Engine: engine));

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
        Assert.Equal("Google rejected the Gemini key · the last 2 utterances were not voiced", page.TextOf("engine-fallback-title"));
    }

    [Fact]
    public void The_offer_clears_when_the_other_engine_stops_being_ready_and_a_dismissal_holds_until_a_later_failure()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        PageStep[] offered = [.. GeminiInEffect(rig), Deliver(Failed(1, EngineName.Gemini))];

        var unready = Run([.. offered, Deliver(LocalNotDownloaded)]);
        Assert.True(unready.IsHidden(Banner));
        Assert.True(unready.IsHidden("setbacks"));
        Assert.Equal("Gemini could not be reached · the last utterance was not voiced",
            Run([.. offered, Deliver(LocalNotDownloaded), Deliver(LocalReady)]).TextOf("engine-fallback-title"));

        PageStep[] dismissed = [.. offered, Click("engine-fallback-dismiss"), Deliver(Failed(1, EngineName.Gemini, revision: 4))];
        Assert.True(Run(dismissed).IsHidden(Banner));
        var later = Run([.. dismissed, Deliver(Failed(2, EngineName.Gemini))]);
        Assert.False(later.IsHidden(Banner));
        Assert.Empty(Intents(later));

        var recovered = Run([.. offered, Deliver(Voiced(2, EngineName.Gemini))]);
        Assert.True(recovered.IsHidden(Banner));
        Assert.True(Run([.. offered, Deliver(View(rig, "gemini", saved: "local"))]).IsHidden(Banner));

        // Local failing while no Gemini key is stored offers nothing.
        Assert.True(Run([.. rig.Sent.Select(Deliver), Deliver(NoKey), Deliver(LocalReady), Deliver(View(rig, "local")),
            Deliver(Failed(1, EngineName.Local, FailureCause.EngineError))]).IsHidden(Banner));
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
}
