using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Normal app startup warms a saved ready local engine in the background without acting as a route switch, setting
/// <c>outgoing.translatingPending</c>, playing cues, or unlocking Listening (T2, G5, G14, G25, G30); hidden Windows
/// sign-in starts (<c>--tray</c>), saved cloud starts, and unready local starts spawn no preparation at launch.
/// </summary>
public sealed class StartupPreparationTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly StepFailure FailedLoad = new(FailureCause.EngineError, "The local engine could not load its models.");

    [Fact]
    public async Task Normal_startup_with_saved_ready_local_warms_once_without_pending_switch_cues_or_unlocking_listening()
    {
        using var storage = PrepareSavedStorage(EngineName.Local, listening: true);
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();
        StandInEndpoint? headphones = null;
        StandInProcess? callApp = null;

        using var app = new AppRig(
            storage: storage,
            local: local,
            beforeStart: rig =>
            {
                AddSavedDevices(rig, out headphones, out callApp);
            });
        app.PageLoaded();

        await Entered(warmup);
        Assert.Equal(1, local.PreparationCount);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
        Assert.False((bool)app.View["incoming"]!["pending"]!);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
        Assert.False((bool)app.View["headphoneTest"]!["active"]!);
        Assert.Null(callApp!.LoopbackEndpoint);
        app.Advance(Second);
        Assert.All(headphones!.Handed, sample => Assert.Equal(0, sample));

        warmup.Finish();
        WaitForStartupWarmupDone(app);
        app.Advance(Second);

        Assert.Equal(1, local.PreparationCount);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
        Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
        Assert.Null(callApp.LoopbackEndpoint);
        Assert.Empty(app.EntriesSent);
        Assert.Empty(local.Steps);
        Assert.All(headphones.Handed, sample => Assert.Equal(0, sample));
    }

    [Theory]
    [InlineData(true, EngineName.Local, true)]
    [InlineData(false, EngineName.Gemini, true)]
    [InlineData(false, EngineName.Local, false)]
    public void Hidden_saved_cloud_and_unready_local_starts_spawn_no_preparation_at_launch(
        bool startHidden, EngineName savedEngine, bool ready)
    {
        using var storage = PrepareSavedStorage(savedEngine, listening: false);
        var local = new ScriptedEngine(EngineName.Local);
        var gemini = new ScriptedEngine(EngineName.Gemini);
        if (ready)
        {
            local.SetReady(true);
            gemini.SetReady(true);
        }

        using var app = new AppRig(storage: storage, local: local, gemini: gemini, startHidden: startHidden);
        app.PageLoaded();
        app.Advance(Second);

        Assert.Equal(0, local.PreparationCount);
        Assert.Equal(0, gemini.PreparationCount);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
    }

    [Theory]
    [InlineData("translating")]
    [InlineData("incoming")]
    [InlineData("headphone-test")]
    public async Task An_early_switch_or_test_shares_startup_warmup_and_holds_its_barrier_until_prepared(string route)
    {
        using var storage = PrepareSavedStorage(EngineName.Local, listening: false);
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();
        StandInEndpoint? headphones = null;
        StandInProcess? callApp = null;

        using var app = new AppRig(
            storage: storage,
            local: local,
            beforeStart: rig => AddSavedDevices(rig, out headphones, out callApp));
        app.PageLoaded();
        await Entered(warmup);

        if (route == "translating")
        {
            Assert.True((bool)SendIntentWhileHeld(app, 10, Intent.OutgoingModeName, """{"mode":"translating"}""")["accepted"]!);
            Assert.Equal("off", app.Mode);
            Assert.True((bool)app.View["outgoing"]!["translatingPending"]!);
            app.Advance(Second);
            Assert.All(headphones!.Handed, sample => Assert.Equal(0, sample));
            var cueStart = headphones.Handed.Length;
            app.Hold();
            app.Advance(Second);
            Assert.Empty(local.Steps);
            // Pressing push-to-talk while Translating is pending still plays Off's mode sound (G30), never Translating's.
            HeardCues.AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
        }
        else if (route == "incoming")
        {
            Assert.True((bool)SendIntentWhileHeld(app, 10, Intent.IncomingModeName, """{"mode":"on"}""")["accepted"]!);
            Assert.False((bool)app.View["incoming"]!["on"]!);
            Assert.True((bool)app.View["incoming"]!["pending"]!);
            Assert.Null(callApp!.LoopbackEndpoint);
            app.Advance(Second);
            Assert.All(headphones!.Handed, sample => Assert.Equal(0, sample));
        }
        else
        {
            Assert.True((bool)SendIntentWhileHeld(app, 10, Intent.StartHeadphoneTestName, "{}")["accepted"]!);
            Assert.True((bool)app.View["headphoneTest"]!["active"]!);
            Assert.False((bool)app.View["headphoneTest"]!["awaitingHold"]!);
            app.Advance(Second);
            Assert.All(headphones!.Handed, sample => Assert.Equal(0, sample));
            var cueStart = headphones.Handed.Length;
            app.Hold();
            app.Advance(Second);
            Assert.Empty(local.Steps);
            HeardCues.AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
        }

        Assert.Equal(1, local.PreparationCount);

        warmup.Finish();
        if (route == "translating")
        {
            app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
            Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
            app.Hold();
            Assert.IsType<RecognizeGiven>(Assert.Single(local.Steps).Given);
        }
        else if (route == "incoming")
        {
            app.WaitForView(view => (bool)view["incoming"]!["on"]!);
            Assert.False((bool)app.View["incoming"]!["pending"]!);
            Assert.NotNull(callApp!.LoopbackEndpoint);
        }
        else
        {
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
            app.Hold();
            Assert.IsType<RecognizeGiven>(Assert.Single(local.Steps).Given);
        }

        Assert.Equal(1, local.PreparationCount);
    }

    [Fact]
    public async Task Listening_unlocked_during_startup_warmup_shares_the_load_and_holds_call_app_capture_until_prepared()
    {
        using var storage = PrepareSavedStorage(EngineName.Local, listening: true);
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();
        StandInProcess? callApp = null;

        using var app = new AppRig(
            storage: storage,
            local: local,
            beforeStart: rig => AddSavedDevices(rig, out _, out callApp));
        app.PageLoaded();
        await Entered(warmup);

        Assert.True((bool)app.PageAsks("pass-through", 11)["accepted"]!);
        Assert.Equal("pass-through", app.Mode);
        Assert.True((bool)app.View["incoming"]!["listeningPending"]!);
        Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
        Assert.Null(callApp!.LoopbackEndpoint);
        Assert.Equal(1, local.PreparationCount);

        warmup.Finish();
        app.WaitForView(view => (bool)view["incoming"]!["listeningActive"]!);

        Assert.False((bool)app.View["incoming"]!["listeningPending"]!);
        Assert.NotNull(callApp.LoopbackEndpoint);
        Assert.Equal(1, local.PreparationCount);
    }

    [Fact]
    public async Task A_failed_unattended_startup_warmup_emits_no_failure_and_a_later_switch_retries_cleanly()
    {
        using var storage = PrepareSavedStorage(EngineName.Local, listening: false);
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();
        StandInEndpoint? headphones = null;

        using var app = new AppRig(
            storage: storage,
            local: local,
            beforeStart: rig => AddSavedDevices(rig, out headphones, out _));
        app.PageLoaded();
        await Entered(warmup);

        warmup.Finish(FailedLoad);
        WaitForStartupWarmupDone(app);
        app.Advance(Second);

        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
        Assert.Empty(app.EntriesSent);
        Assert.All(headphones!.Handed, sample => Assert.Equal(0, sample));

        Assert.True((bool)app.PageAsks("translating", 12)["accepted"]!);
        app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
        Assert.Equal(2, local.PreparationCount);

        app.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(local.Steps).Given);
        Assert.Null(app.Entry(1)["failure"]);
    }

    [Fact]
    public async Task Changing_model_set_or_processing_during_startup_warmup_abandons_it_and_prepares_the_new_choice_before_activating()
    {
        using var storage = PrepareSavedStorage(EngineName.Local, listening: false);
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();

        using var app = new AppRig(
            storage: storage,
            local: local,
            beforeStart: rig => AddSavedDevices(rig, out _, out _));
        app.PageLoaded();
        var staleCancelled = await Entered(warmup);

        // User requests Translating while startup warmup is running, then switches model set before warmup finishes.
        Assert.True((bool)SendIntentWhileHeld(app, 13, Intent.OutgoingModeName, """{"mode":"translating"}""")["accepted"]!);
        Assert.Equal("off", app.Mode);
        Assert.True((bool)app.View["outgoing"]!["translatingPending"]!);

        using var fresh = local.HoldPreparation();
        local.PendReload(set: true);
        await Entered(fresh);

        Assert.True(staleCancelled.IsCancellationRequested);
        Assert.Equal(2, local.PreparationCount);
        Assert.Equal("off", app.Mode);
        Assert.True((bool)app.View["outgoing"]!["translatingPending"]!);

        // Completing the stale warmup cannot activate Translating early; only the new preparation commits the switch.
        warmup.Finish();
        app.Settle();
        Assert.Equal("off", app.Mode);

        fresh.Finish();
        app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
        Assert.False((bool)app.View["outgoing"]!["translatingPending"]!);
    }

    private static void WaitForStartupWarmupDone(AppRig app) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            app.Settle();
            DirectionsView? view = null;
            app.WindowThread.Run(() => view = app.Host.LatestView);
            return view is { LocalModelsPreparing: false };
        }, EventWait.Limit), "Startup warmup did not settle.");

    private static ScratchFolder PrepareSavedStorage(EngineName engine, bool listening)
    {
        var storage = new ScratchFolder();
        var settings = SettingsStore.Open(storage.Path);
        Assert.True(settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
        Assert.True(settings.ChooseHeadphones(new DeviceChoice("headphones-1", "Studio Headphones")).IsSaved);
        Assert.True(settings.ChooseCallApp(DirectionsRig.Discord).IsSaved);
        var profile = settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "We are playing Apex Legends.");
        Assert.True(settings.SelectProfile(profile.ProfileId!).IsSaved);
        Assert.True(settings.ChooseEngine(engine).IsSaved);
        Assert.True(settings.SetListening(listening).IsSaved);
        return storage;
    }

    private static void AddSavedDevices(AppRig rig, out StandInEndpoint headphones, out StandInProcess callApp)
    {
        rig.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        headphones = rig.Edge.AddHeadphones("headphones-1", "Studio Headphones", StandInAudioEdge.Mono48k);
        callApp = rig.Edge.AddProcess(
            20, 0, 200, DirectionsRig.Discord.Path, DirectionsRig.Discord.ProductName, DirectionsRig.Discord.CompanyName, format: DirectionsRig.Mono16k);
    }

    private static Task<CancellationToken> Entered(ScriptedPreparation preparation) => preparation.Entered.WaitAsync(Second * 5);

    // Sends an intent and waits for its answer without AppRig's automatic post-switch wait, because startup warmup is
    // already dequeued and held open by the test.
    private static JsonObject SendIntentWhileHeld(AppRig app, long id, string name, string argumentsJson)
    {
        var json = $$"""{"type":"intent","id":{{id}},"name":"{{name}}","arguments":{{argumentsJson}}}""";
        app.WindowThread.Run(() => app.Host.Receive(json));
        app.Settle();
        JsonObject? answer = null;
        Assert.True(SpinWait.SpinUntil(() =>
        {
            answer = app.Sent
                .Select(text => JsonNode.Parse(text)!.AsObject())
                .LastOrDefault(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
            return answer is not null;
        }, EventWait.Limit), $"Intent {id} was not answered.");
        return answer!;
    }
}
