using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

public sealed class PreparedTransitionsTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task Release_playback_cancel_and_a_page_save_proceed_while_prepare_has_not_returned_its_task()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        microphone.Sound = _ => 0.125f;
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        rig.Hold();
        rig.Steps.EndRecognize("First speech");
        rig.Steps.EndTranslate("The call hears this.");
        rig.Steps.EndSynthesize();
        rig.Advance(Second);
        Assert.Empty(rig.ClipFrames());

        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        rig.Gemini.SetReady(true);
        using var blocked = rig.Gemini.HoldPreparation(blockBeforeReturning: true);
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await blocked.Entered.WaitAsync(WaitLimit);
        Assert.Equal("local", Engine(rig.View));

        rig.Keyboard.Up(KeyboardKey.F8);
        await rig.Directions.Drained().WaitAsync(WaitLimit);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.IsType<RecognizeGiven>(rig.Steps.OpenStep<RecognizeGiven>().Given);
        rig.Acknowledge(1);
        rig.Advance(Second);
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
        Assert.NotEmpty(rig.ClipFrames());

        var headphones = rig.Edge.AddHeadphones("chosen-while-preparing", "Other headphones");
        rig.PageSays("""
            {"type":"intent","id":12,"name":"choose-headphones","arguments":{"endpointId":"chosen-while-preparing"}}
            """);
        rig.Settle();
        Assert.Equal(headphones.Endpoint.Id, rig.Settings.Current.Headphones?.Id);
        Assert.True(headphones.Stream!.IsRunning);
        rig.PageSays("""{"type":"intent","id":13,"name":"cancel","arguments":{}}""");
        Assert.Equal("not-voiced", (string?)rig.Entry(2)["outcome"]);
        Assert.Equal("local", Engine(rig.View));

        blocked.AllowReturn();
        blocked.Finish();
        rig.WaitForView(view => Engine(view) == "gemini");
        Assert.Equal("translating", rig.Mode);
        Assert.Equal(headphones.Endpoint.Id, rig.Settings.Current.Headphones?.Id);
        Assert.True(headphones.Stream.IsRunning);

        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Gemini.Steps).Given);
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("translating")]
    [InlineData("test")]
    public async Task A_refused_superseding_save_leaves_the_last_saved_preparation_and_readiness_controls_its_effect(string route)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        if (route == "test")
        {
            rig.PageSays("""{"type":"intent","id":21,"name":"start-headphone-test","arguments":{}}""");
        }
        else
        {
            rig.Tap(KeyboardKey.F9);
        }

        rig.Gemini.SetReady(true);
        using var pending = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        var abandoned = await pending.Entered.WaitAsync(WaitLimit);
        using (rig.DenyCreatingSettingsFiles())
        {
            Assert.False(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        }

        rig.Settle();
        Assert.Equal(EngineName.Gemini, rig.Settings.Current.Engine);
        Assert.Equal("local", Engine(rig.View));
        Assert.False(abandoned.IsCancellationRequested);
        if (route == "ready")
        {
            pending.Finish();
            rig.WaitForView(view => Engine(view) == "gemini");
            Assert.Equal("translating", rig.Mode);
            return;
        }

        rig.Gemini.SetReady(false);
        rig.WaitForView(view => Engine(view) == "gemini");
        Assert.True(abandoned.IsCancellationRequested);
        Assert.Equal("off", rig.Mode);
        Assert.False((bool)rig.View["headphoneTest"]!["active"]!);
        var setback = route == "test" ? rig.View["headphoneTest"]!["setback"]! : rig.View["outgoing"]!["setback"]!;
        Assert.Contains("Enter an API key", setback.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(rig.Gemini.Steps);

        pending.Finish();
        rig.Hold();
        Assert.Empty(rig.EntriesSent);
        Assert.False(rig.Gemini.IsReady);
        Assert.Equal("off", rig.Mode);
        Assert.Equal(EngineName.Gemini, rig.Settings.Current.Engine);
    }

    [Theory]
    [InlineData("outgoing-mode")]
    [InlineData("start-headphone-test")]
    public async Task A_route_requested_during_engine_selection_uses_the_new_effective_engines_preparation(string routeIntent)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        rig.Gemini.SetReady(true);
        using var selection = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await selection.Entered.WaitAsync(WaitLimit);

        using var oldRoute = rig.Local.HoldPreparation();
        var arguments = routeIntent == "start-headphone-test" ? "{}" : """{"mode":"translating"}""";
        rig.PageSays($$"""{"type":"intent","id":31,"name":"{{routeIntent}}","arguments":{{arguments}}}""");
        var old = await oldRoute.Entered.WaitAsync(WaitLimit);

        using var rebound = rig.Gemini.HoldPreparation();
        selection.Finish();
        rig.WaitForView(view => Engine(view) == "gemini");
        await rebound.Entered.WaitAsync(WaitLimit);
        Assert.True(old.IsCancellationRequested);
        oldRoute.Finish(new StepFailure(FailureCause.EngineError, "Old preparation ended with an error."));
        rig.Hold();
        Assert.Empty(rig.EntriesSent);
        Assert.Equal("off", rig.Mode);
        Assert.False((bool)rig.View["headphoneTest"]!["awaitingHold"]!);

        rebound.Finish();
        rig.WaitForView(view => routeIntent == "start-headphone-test"
            ? (bool)view["headphoneTest"]!["awaitingHold"]!
            : (string?)view["outgoing"]!["mode"] == "translating");
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Gemini.Steps).Given);
        Assert.Empty(rig.Local.Steps);
        Assert.Null(rig.Entry(1)["failure"]);
    }

    [Theory]
    [InlineData("outgoing-mode")]
    [InlineData("start-headphone-test")]
    public async Task An_engine_choice_supersedes_an_earlier_mode_or_test_request(string routeIntent)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        using var route = rig.Local.HoldPreparation();
        var arguments = routeIntent == "start-headphone-test" ? "{}" : """{"mode":"translating"}""";
        rig.PageSays($$"""{"type":"intent","id":31,"name":"{{routeIntent}}","arguments":{{arguments}}}""");
        var abandoned = await route.Entered.WaitAsync(WaitLimit);

        rig.Gemini.SetReady(true);
        using var selection = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await selection.Entered.WaitAsync(WaitLimit);
        rig.Settle();
        Assert.True(abandoned.IsCancellationRequested);
        route.Finish(new StepFailure(FailureCause.EngineError, "Superseded preparation failed."));
        selection.Finish();
        rig.WaitForView(view => Engine(view) == "gemini");
        rig.Hold();
        Assert.Empty(rig.EntriesSent);
        Assert.Equal("off", rig.Mode);
        Assert.False((bool)rig.View["headphoneTest"]!["active"]!);
    }

    [Fact]
    public async Task A_superseding_saved_engine_remains_effective_after_the_old_selection_finishes()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Gemini.SetReady(true);
        using var superseded = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        var abandoned = await superseded.Entered.WaitAsync(WaitLimit);

        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        rig.Settle();
        Assert.True(abandoned.IsCancellationRequested);
        superseded.Finish();
        Assert.True((bool)rig.PageAsks("translating", id: 41)["accepted"]!);
        rig.Hold();

        Assert.Equal(EngineName.Local, rig.Settings.Current.Engine);
        Assert.Equal("local", Engine(rig.View));
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
        Assert.Empty(rig.Gemini.Steps);
    }

    [Fact]
    public async Task Shutdown_abandons_preparing_selection_and_route_without_waiting_for_the_engine()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Gemini.SetReady(true);
        using var selection = rig.Gemini.HoldPreparation(blockBeforeReturning: true);
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        var selecting = await selection.Entered.WaitAsync(WaitLimit);
        using var route = rig.Local.HoldPreparation();
        Assert.True((bool)rig.PageAsks("translating", id: 51)["accepted"]!);
        var switching = await route.Entered.WaitAsync(WaitLimit);
        var before = rig.Sent.Count;

        await Task.Run(rig.Parts.Shutdown).WaitAsync(WaitLimit);
        Assert.True(selecting.IsCancellationRequested);
        Assert.True(switching.IsCancellationRequested);
        selection.AllowReturn();
        selection.Finish();
        route.Finish();
        rig.WindowThread.Drain();
        Assert.Equal(before, rig.Sent.Count);
        Assert.Equal("off", rig.Mode);
        Assert.Equal("local", Engine(rig.View));
    }

    private static string? Engine(JsonObject view) => (string?)view["engine"]!["name"];
}
