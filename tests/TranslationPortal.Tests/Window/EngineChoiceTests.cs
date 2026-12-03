using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class EngineChoiceTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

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
        Assert.Contains("<p class=\"toast\" data-key=\"save\" title=\"Engine choice saved.\">Engine choice saved.</p>", pending.Dom, StringComparison.Ordinal);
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
