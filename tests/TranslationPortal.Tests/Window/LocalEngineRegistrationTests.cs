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
        Assert.True(SpinWait.SpinUntil(() => Outcome(app, 2) == "failed", Generous), Told(app));
        // Answered by the new host, which has loaded the model: silence holds no words.
        Assert.Equal("no speech", (string?)app.Entry(2)["failure"]!["cause"]);
    }

    // The switch takes effect once the real host has loaded the model, which can take seconds while other checks run.
    private static void WaitForTranslating(AppRig app) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            app.Settle();
            return app.Mode == "translating";
        }, Generous), Told(app));

    private static string Told(AppRig app) => $"Mode {app.Mode}; entries: {string.Join(" ", app.EntriesSent)}";

    private static string Lacks(JsonObject view) => view["outgoing"]!["translatingLacks"]!.ToJsonString();

    private static string? Outcome(AppRig app, int number)
    {
        app.Settle();
        return app.EntriesSent.LastOrDefault(entry => (int)entry["number"]! == number)?["outcome"]?.GetValue<string>();
    }
}
