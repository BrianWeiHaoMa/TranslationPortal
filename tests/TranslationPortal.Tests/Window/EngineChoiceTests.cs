using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class EngineChoiceTests
{
    private static readonly TimeSpan WaitLimit = EventWait.Limit;

    [Fact]
    public async Task A_saved_cloud_choice_keeps_showing_and_stamping_the_old_engine_until_prepared()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        using var preparation = rig.Gemini.HoldPreparation();

        rig.PageChoosesEngine(EngineName.Gemini, 80);
        Assert.Equal(EngineName.Gemini, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
        await preparation.Entered.WaitAsync(WaitLimit);

        var pending = Run([.. rig.Sent.Select(Deliver), Click("nav-engines")]);
        Assert.Equal("Local engine", pending.TextOf("engine-name"));
        Assert.Equal("Local", pending.TextOf("engine-kind"));
        // "confirmations as short-lived toasts that push nothing": the save confirms in a toast, not in #save-feedback.
        Assert.Equal(["Gemini selected."], ToastsShown(pending));
        Assert.True(pending.IsHidden("save-feedback"));
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
        Assert.Empty(rig.Gemini.Steps);
        rig.Steps.EndRecognize("First speech");
        rig.Steps.EndTranslate("First translation");
        rig.Steps.EndSynthesize();
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromSeconds(1));

        preparation.Finish();
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Gemini.Steps).Given);
        var switched = Run([.. rig.Sent.Select(Deliver), Click("nav-engines")]);
        Assert.True(switched.IsShown("engine-name"));
        Assert.Equal("Gemini", switched.TextOf("engine-name"));
        Assert.Equal("Cloud", switched.TextOf("engine-kind"));
    }

    [Fact]
    public async Task The_page_can_keep_the_effective_engine_while_the_saved_choice_is_preparing()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);
        rig.PageLoaded();
        using var held = rig.Gemini.HoldPreparation();
        rig.PageChoosesEngine(EngineName.Gemini, 80);
        var cancellation = await held.Entered.WaitAsync(WaitLimit);
        rig.Settle();

        var page = Run([.. rig.Sent.Select(Deliver), Click("nav-engines"), Click("select-local")]);
        var keep = Assert.Single(page.Posted.Select(text => JsonNode.Parse(text)), message => (string?)message?["type"] == "intent");
        Assert.Equal("Local engine", page.TextOf("engine-name"));
        Assert.Equal("local", (string?)keep!["arguments"]?["engine"]);
        rig.PageSays(keep.ToJsonString());
        rig.Settle();
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(EngineName.Local, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
        held.Finish();
        rig.Settle();
        Assert.DoesNotContain(rig.ViewsSent, view => (string?)view["engine"]!["name"] == "gemini");
    }

    [Theory]
    [InlineData(EngineName.Gemini)]
    [InlineData(EngineName.Local)]
    public void A_choice_of_an_engine_that_is_not_ready_is_refused_and_changes_nothing(EngineName unready)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var ready = unready == EngineName.Gemini ? EngineName.Local : EngineName.Gemini;
        rig.Gemini.SetReady(unready != EngineName.Gemini);
        rig.Local.SetReady(unready != EngineName.Local);
        Assert.True(rig.Settings.ChooseEngine(ready).IsSaved);
        rig.Settle();
        rig.PageLoaded();

        var answer = rig.PageAsks(80, "choose-engine", new JsonObject { ["engine"] = unready.Name() });

        Assert.False((bool)answer["accepted"]!);
        Assert.Contains("before selecting", (string?)answer["reason"], StringComparison.Ordinal);
        // The engine's own words, from its description.
        Assert.Equal(EngineRegistry.Describe(unready).SelectRefused, (string?)answer["reason"]);
        Assert.Equal(ready, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
        Assert.Equal(ready.Name(), (string?)rig.View["engine"]!["name"]);
        Assert.Equal(ready.Name(), (string?)rig.View["engine"]!["savedName"]);
        Assert.Equal(0, (unready == EngineName.Gemini ? rig.Gemini : rig.Local).PreparationCount);
    }

    [Fact]
    public async Task The_engine_in_effect_can_be_kept_while_another_prepares_even_once_it_is_not_ready()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);
        rig.PageLoaded();
        using var held = rig.Gemini.HoldPreparation();
        rig.PageChoosesEngine(EngineName.Gemini, 80);
        await held.Entered.WaitAsync(WaitLimit);
        rig.Local.SetReady(false);
        rig.Settle();

        var answer = rig.PageAsks(81, "choose-engine", new JsonObject { ["engine"] = "local" });

        Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
        Assert.Equal(EngineName.Local, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_denied_engine_choice_leaves_the_saved_effective_and_displayed_engine_unchanged(bool denyCreate)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);
        rig.PageLoaded();
        var initial = rig.Sent;
        PageStep[] choose = [.. initial.Select(Deliver), Click("nav-engines"), Click("select-gemini")];
        var requested = Assert.Single(Run(choose).Posted.Select(text => JsonNode.Parse(text)), message => (string?)message?["type"] == "intent");
        Assert.Equal("choose-engine", (string?)requested!["name"]);
        Assert.Equal("gemini", (string?)requested["arguments"]?["engine"]);

        using (denyCreate
            ? rig.DenyCreatingSettingsFiles()
            : File.Open(Path.Combine(rig.Settings.Folder, SettingsStore.FileName), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            rig.PageSays(requested.ToJsonString());
        }

        rig.Settle();
        var page = Run([.. choose, .. rig.Sent.Skip(initial.Count).Select(Deliver)]);
        Assert.Equal("Local engine", page.TextOf("engine-name"));
        Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Equal(EngineName.Local, rig.Settings.Current.Engine);
        Assert.Equal(EngineName.Local, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
        Assert.Equal(0, rig.Gemini.PreparationCount);
    }

}
