using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// When TranslationPortal starts, on Settings → General's On this PC card, through the composed app and headless Edge:
/// shown only as the startup file holds it, kept for this PC alone and never in the saved settings, an export, or what an
/// import replaces (G6, G23, G31, State: Startup on this PC), and read by the next start.
/// </summary>
public sealed partial class StartModePageTests
{
    private const string General = "nav-general";
    private const string PassThrough = "start-mode-pass-through";

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1080, 720, false)]
    [InlineData(1280, 800, true)]
    [InlineData(1920, 1009, false)]
    public void The_row_fits_the_card_and_says_it_is_for_this_PC_only(int width, int height, bool dark)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(dark ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(General), Reveal(PassThrough),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#start-mode-label"),
            ControlsFit(".on-this-pc-card", ".start-mode-choices"),
        ]);

        Assert.Equal("When TranslationPortal starts", run.TextOf("start-mode-label"));
        Assert.Contains("This PC only · not included in exports", run.Dom, StringComparison.Ordinal);
        Assert.Equal("true", Checked(run, "start-mode-off"));
        Assert.Equal("false", Checked(run, PassThrough));
        Assert.False(run.IsDisabled(PassThrough));
    }

    [Fact]
    public void A_choice_shows_once_kept_in_the_startup_file_alone_and_a_refused_one_leaves_off_shown()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        var savedBefore = File.ReadAllBytes(storage.File(SettingsStore.FileName));
        app.PageLoaded();
        PageStep[] click = [.. app.Sent.Select(Deliver), Click(General), Click(PassThrough)];

        var asked = Run(click);
        var intent = Assert.Single(asked.Posted.Select(text => JsonNode.Parse(text)!.AsObject()),
            message => (string?)message["type"] == WindowMessages.IntentType);
        Assert.Equal("set-start-mode", (string?)intent["name"]);
        Assert.Equal("pass-through", (string?)intent["arguments"]!["mode"]);
        Assert.Equal("false", Checked(asked, PassThrough));

        var at = app.Sent.Count;
        using (storage.DenyCreatingFiles())
        {
            app.PageSays(intent.ToJsonString());
            app.Settle();
        }

        var refused = Run([.. click, .. app.Sent.Skip(at).Select(Deliver)]);
        Assert.Equal("false", Checked(refused, PassThrough));
        Assert.Equal("true", Checked(refused, "start-mode-off"));
        Assert.False(refused.IsHidden("save-feedback"));
        Assert.False(File.Exists(storage.File("startup.json")));

        app.PageSays(intent.ToJsonString());
        app.Settle();
        var saved = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.Equal("true", Checked(saved, PassThrough));
        Assert.True(new StartupFile(storage.Path).Current.StartInPassThrough);

        // Nothing G23 covers holds it: not settings.json, not an export.
        using var carried = new ScratchFolder();
        var export = carried.File("this-pc.tpsettings");
        Assert.True(app.Settings.Export(export).IsSaved);
        Assert.Equal(savedBefore, File.ReadAllBytes(storage.File(SettingsStore.FileName)));
        Assert.DoesNotContain("startInPassThrough", File.ReadAllText(export), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("startMode", File.ReadAllText(export), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_next_start_reads_the_choice_and_an_import_leaves_it_as_it_was()
    {
        using var storage = new ScratchFolder();
        Assert.True(new StartupFile(storage.Path).Update(choices => choices with { StartInPassThrough = true }));
        using var app = new AppRig(storage: storage, beforeStart: rig =>
        {
            rig.Edge.AddMicrophone(DirectionsRig.MicrophoneId, DirectionsRig.MicrophoneName);
            Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice(DirectionsRig.MicrophoneId, DirectionsRig.MicrophoneName)).IsSaved);
        });
        app.PageLoaded();
        Assert.Equal("pass-through", app.Mode);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Assert.True(other.SetCloseToTray(true).IsSaved);
        using var carried = new ScratchFolder();
        var file = carried.File("other.tpsettings");
        Assert.True(other.Export(file).IsSaved);
        Assert.True(app.Settings.Import(app.Settings.ReadImport(file).Import!).IsSaved);
        app.Settle();

        Assert.True(new StartupFile(storage.Path).Current.StartInPassThrough);
        var run = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.Equal("true", Checked(run, PassThrough));
    }

    private static string Checked(PageRun run, string id) =>
        new Regex($"id=\"{id}\"[^>]*aria-checked=\"(true|false)\"").Match(run.Dom).Groups[1].Value;
}
