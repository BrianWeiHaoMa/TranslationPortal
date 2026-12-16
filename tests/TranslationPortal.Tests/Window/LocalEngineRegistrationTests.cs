using System.Diagnostics;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The app's own registration of the local engine, with the real engine host, as the page sees it: readiness is the
/// models' presence (G1, G21), and a host that exits fails the utterance it held with its cause and the failure sound
/// while a new host serves the next (the G7 entry, G19).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalEngineRegistrationTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public void With_the_models_present_choosing_the_local_engine_makes_it_effective_translating_is_accepted_and_shutdown_ends_its_host()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path));
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.Settle();
        app.PageLoaded();
        Assert.Contains("engine-not-ready", Lacks(app.View), StringComparison.Ordinal);

        app.PageChoosesEngine(EngineName.Local, 90);
        // The choice takes effect once the real host has loaded the model.
        Assert.True(SpinWait.SpinUntil(() =>
        {
            app.Settle();
            return (string?)app.View["engine"]!["name"] == "local";
        }, Generous), Told(app));

        Assert.True((bool?)app.View["engine"]!["isLocal"]);
        Assert.Equal("[]", Lacks(app.View));
        Assert.True((bool)app.PageAsks("translating", 91)["accepted"]!);
        WaitForTranslating(app);
        var host = RealLocalEngine.OneHost();

        app.Parts.Shutdown();
        Assert.True(RealLocalEngine.Ends(host, TimeSpan.Zero), "Shutdown left the engine host running.");
    }

    [Fact]
    public void A_spanish_profile_under_the_ready_local_engine_lacks_no_language_and_its_voices_offer_spanish_with_a_default()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path));
        app.MakeEverythingPresent();
        var created = app.Settings.CreateProfile("Japanese to Spanish", Language.Japanese, Language.Spanish, "");
        Assert.True(created.IsSaved);
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();

        Assert.Equal("[]", Lacks(app.View));
        Assert.Null(app.View["languageLacks"]!["outgoing"]);
        var spanish = VoicesPage.Voices(app)["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == "es")!;
        Assert.Equal(["ef_dora", "em_alex", "em_santa"], spanish["voices"]!.AsArray().Select(voice => (string?)voice));
        Assert.Equal("ef_dora", (string?)spanish["default"]);
        Assert.True((bool)app.PageAsks("translating", 94)["accepted"]!);
        WaitForTranslating(app);
    }

    [Fact]
    public void Without_the_models_the_local_engine_lacks_its_models_and_translating_is_refused()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path, present: false));
        app.MakeEverythingPresent();
        app.PageLoaded();

        Assert.Equal("local", (string?)app.View["engine"]!["name"]);
        Assert.Contains("engine-not-ready", Lacks(app.View), StringComparison.Ordinal);
        Assert.False((bool)app.PageAsks("translating", 92)["accepted"]!);
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public void An_utterance_whose_host_is_killed_fails_with_its_cause_and_the_failure_sound_and_a_new_host_serves_the_next()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path));
        var microphone = app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 93)["accepted"]!);
        WaitForTranslating(app);
        var first = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(first);

        // Sound, so the model computes (silence is answered without it): two of Whisper's 30-second windows, some four
        // seconds here.
        microphone.Sound = _ => 0.25f;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromSeconds(40));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
        RealLocalEngine.WaitUntilComputing(first, idle);
        var beforeFailure = headphones.Handed.Length;
        using (var process = Process.GetProcessById(first))
        {
            process.Kill();
        }

        Assert.True(SpinWait.SpinUntil(() => Outcome(app, 1) == "failed", Generous), Told(app));
        Assert.Equal("engine error", (string?)app.Entry(1)["failure"]!["cause"]);
        Assert.Equal(StepFailure.EngineStopped.Sentence, (string?)app.Entry(1)["failure"]!["sentence"]);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Contains(headphones.Handed[beforeFailure..], sample => sample != 0);

        RealLocalEngine.OneHost(not: first);
        microphone.Sound = null;
        app.Hold();
        // Answered by the new host, which has loaded the model: silence holds no words.
        // "An utterance in which the engine recognizes no words ... leaves no entry in the transcript" (G19).
        Assert.True(SpinWait.SpinUntil(() => Withdrawn(app, 2), Generous), Told(app));
    }

    [Fact]
    public void A_local_utterance_under_way_when_the_cloud_engine_is_selected_is_served_by_its_host_which_then_ends_and_local_again_loads_first()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => RealLocalEngine.OpenModels(path), scriptedCloud: true);
        var microphone = app.MakeEverythingPresent();
        app.Gemini.SetReady(true);
        app.Settle();
        app.PageLoaded();
        WaitForEngine(app, "local");
        Assert.True((bool)app.PageAsks("translating", 94)["accepted"]!);
        WaitForTranslating(app);
        var first = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(first);

        // Two of Whisper's 30-second windows: the recognition is under way when the cloud engine is selected.
        microphone.Sound = _ => 0.25f;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromSeconds(40));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
        microphone.Sound = null;
        RealLocalEngine.WaitUntilComputing(first, idle);
        app.PageChoosesEngine(EngineName.Gemini, 95);
        WaitForEngine(app, "gemini");
        // Past the time a late press could still bring the earlier stamp: only the utterance keeps the engine.
        app.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal([first], RealLocalEngine.Hosts());

        // Its recognition is answered by the host that held it, not failed by a release: the test model hears no words in
        // the tone.
        // "An utterance in which the engine recognizes no words ... leaves no entry in the transcript" (G19).
        Assert.True(SpinWait.SpinUntil(() => Withdrawn(app, 1), Generous), Told(app));
        Assert.Empty(app.Steps.Given<RecognizeGiven>());

        // Then, once a press can no longer bring the earlier stamp, no host remains, and none starts while a cloud
        // utterance runs.
        app.Advance(TimeSpan.FromSeconds(2));
        Assert.True(RealLocalEngine.Ends(first, Generous), "The released host is still running.");
        Assert.False(SpinWait.SpinUntil(() => RealLocalEngine.Hosts().Count > 0, TimeSpan.FromSeconds(2)), "A host started after the release.");
        app.Hold();
        app.Steps.EndRecognize("Hello");
        app.Steps.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, "The provider could not be reached.");
        app.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal("failed", Outcome(app, 2));
        Assert.Empty(RealLocalEngine.Hosts());

        // The local engine selected again shows as selected only once a new host has loaded.
        using (var held = new HeldModelFile(Directory.GetFiles(Path.Combine(storage.Path, "models"), "*-recognition.bin").Single()))
        {
            app.PageChoosesEngine(EngineName.Local, 96);
            Assert.True(held.Opened(Generous));
            RealLocalEngine.OneHost(not: first);
            app.Settle();
            Assert.Equal("gemini", (string?)app.View["engine"]!["name"]);
        }

        WaitForEngine(app, "local");
        var second = RealLocalEngine.OneHost(not: first);
        app.Hold();
        // Answered by the new host, which has loaded the model: silence holds no words.
        // "An utterance in which the engine recognizes no words ... leaves no entry in the transcript" (G19).
        Assert.True(SpinWait.SpinUntil(() => Withdrawn(app, 3), Generous), Told(app));
        Assert.Equal([second], RealLocalEngine.Hosts());
    }

    [Fact]
    public void Cloud_then_local_again_while_a_local_utterance_is_under_way_fails_no_step_and_ends_no_host()
    {
        using var app = new AppRig(openLocalModels: path => RealLocalEngine.OpenModels(path), scriptedCloud: true);
        var microphone = app.MakeEverythingPresent();
        app.Gemini.SetReady(true);
        app.Settle();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 97)["accepted"]!);
        WaitForTranslating(app);
        var first = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(first);

        microphone.Sound = _ => 0.25f;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromSeconds(40));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
        microphone.Sound = null;
        RealLocalEngine.WaitUntilComputing(first, idle);
        app.PageChoosesEngine(EngineName.Gemini, 98);
        WaitForEngine(app, "gemini");
        app.PageChoosesEngine(EngineName.Local, 99);
        WaitForEngine(app, "local");

        // "An utterance in which the engine recognizes no words ... leaves no entry in the transcript" (G19).
        Assert.True(SpinWait.SpinUntil(() => Withdrawn(app, 1), Generous), Told(app));
        app.Advance(TimeSpan.FromSeconds(2));
        app.Hold();
        // "An utterance in which the engine recognizes no words ... leaves no entry in the transcript" (G19).
        Assert.True(SpinWait.SpinUntil(() => Withdrawn(app, 2), Generous), Told(app));
        Assert.Equal([first], RealLocalEngine.Hosts());
    }

    [Fact]
    public void Normal_startup_with_saved_ready_local_preloads_the_host_after_startup_preferences_and_releases_after_idle_or_shutdown()
    {
        using var storage = new ScratchFolder();
        File.WriteAllText(Path.Combine(storage.Path, "startup.json"), """{"localProcessorOnly":true}""");
        using var app = new AppRig(storage: storage, openLocalModels: path => RealLocalEngine.OpenModels(path));
        app.MakeEverythingPresent();
        app.PageLoaded();

        // Preload applies startup.json first (ProcessorOnly) and warms one host without leaving Off or setting pending.
        var settled = LocalModelsPage.WaitFor(app, state => (string?)state["runningOn"] is not null);
        Assert.Equal("processor-chosen", (string?)settled["runningOn"]);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
        var preloaded = RealLocalEngine.OneHost();

        // An early or subsequent switch shares that preloaded host rather than spawning a second one.
        Assert.True((bool)app.PageAsks("translating", 100)["accepted"]!);
        WaitForTranslating(app);
        Assert.Equal([preloaded], RealLocalEngine.Hosts());

        // Returning to off and resting 10 minutes releases the preloaded host cleanly.
        Assert.True((bool)app.PageAsks("off", 101)["accepted"]!);
        app.Settle();
        app.Clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
        app.Settle();
        Assert.True(RealLocalEngine.Ends(preloaded, Generous), "The idle preloaded host did not exit after 10 minutes.");
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public void Hidden_startup_with_saved_ready_local_starts_no_host_until_the_user_switches()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => RealLocalEngine.OpenModels(path), startHidden: true);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Advance(TimeSpan.FromSeconds(2));

        Assert.Empty(RealLocalEngine.Hosts());
        Assert.Null(LocalModelsPage.Latest(app)["runningOn"]);

        Assert.True((bool)app.PageAsks("translating", 102)["accepted"]!);
        WaitForTranslating(app);
        var host = RealLocalEngine.OneHost();
        app.Parts.Shutdown();
        Assert.True(RealLocalEngine.Ends(host, TimeSpan.Zero));
    }

    private static void WaitForEngine(AppRig app, string engine) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            app.Settle();
            return (string?)app.View["engine"]!["name"] == engine;
        }, Generous), Told(app));

    // The switch takes effect once the real host has loaded the model, which can take seconds while other checks run.
    private static void WaitForTranslating(AppRig app) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            app.Settle();
            return app.Mode == "translating";
        }, Generous), Told(app));

    private static string Told(AppRig app) => $"Mode {app.Mode}; entries: {string.Join(" ", app.EntriesSent)}";

    private static string Lacks(JsonObject view) => view["outgoing"]!["translatingLacks"]!.ToJsonString();

    private static bool Withdrawn(AppRig app, int number)
    {
        app.Settle();
        return app.WithdrawnSent.Contains(number);
    }

    private static string? Outcome(AppRig app, int number)
    {
        app.Settle();
        return app.EntriesSent.LastOrDefault(entry => (int)entry["number"]! == number)?["outcome"]?.GetValue<string>();
    }
}
