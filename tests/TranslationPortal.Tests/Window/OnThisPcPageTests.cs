using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings → General's On this PC card in the shipped page, through the composed app and headless Edge: Keep running when
/// I close the window, shown only as saved (State: Settings), below the columns and before About so Export and import stay
/// in reach at 800 × 580.
/// </summary>
public sealed partial class OnThisPcPageTests
{
    private const string General = "nav-general";
    private const string Toggle = "close-to-tray-switch";

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void The_card_sits_below_the_columns_before_About_and_fits(int width, int height, bool dark)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(dark ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(General), Reveal(Toggle),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#on-this-pc-title"),
            FitsWithoutClipping("#close-to-tray-label"),
            ControlsFit(".on-this-pc-card", ".switch-track"),
        ]);

        Assert.Equal("On this PC", run.TextOf("on-this-pc-title"));
        Assert.Equal("Keep running when I close the window", run.TextOf("close-to-tray-label"));
        var columns = run.Dom.IndexOf("general-columns", StringComparison.Ordinal);
        var about = run.Dom.IndexOf("id=\"about-title\"", StringComparison.Ordinal);
        var card = run.Dom.IndexOf("id=\"on-this-pc-title\"", StringComparison.Ordinal);
        Assert.True(columns >= 0 && columns < card && card < about, "On this PC is not below the columns before About.");
        Assert.Equal("false", Checked(run));
        Assert.False(run.IsDisabled(Toggle));
    }

    [Fact]
    public void The_switch_shows_only_the_saved_choice_and_a_refused_save_leaves_it_off()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.PageLoaded();
        PageStep[] click = [.. app.Sent.Select(Deliver), Click(General), Click(Toggle)];

        var asked = Run(click);

        var intent = Assert.Single(asked.Posted.Select(text => JsonNode.Parse(text)!.AsObject()),
            message => (string?)message["type"] == WindowMessages.IntentType);
        Assert.Equal("set-close-to-tray", (string?)intent["name"]);
        Assert.Equal("true", (string?)intent["arguments"]!["value"]);
        Assert.Equal("false", Checked(asked));

        var at = app.Sent.Count;
        using (storage.DenyCreatingFiles())
        {
            app.PageSays(intent.ToJsonString());
            app.Settle();
        }

        var refused = Run([.. click, .. app.Sent.Skip(at).Select(Deliver)]);
        Assert.Equal("false", Checked(refused));
        Assert.False(refused.IsHidden("save-feedback"));
        Assert.False(app.Settings.Current.CloseToTray);

        app.PageSays(intent.ToJsonString());
        // The save answers from Settings' own thread; the view showing it follows on the window's.
        Assert.True(SpinWait.SpinUntil(() => app.Settings.Current.CloseToTray, EventWait.Limit));
        app.Settle();

        var saved = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.Equal("true", Checked(saved));
    }

    [Fact]
    public void A_confirmed_import_shows_the_files_choice()
    {
        using var app = new AppRig();
        app.PageLoaded();
        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Assert.True(other.SetCloseToTray(true).IsSaved);
        using var carried = new ScratchFolder();
        var file = carried.File("on.tpsettings");
        Assert.True(other.Export(file).IsSaved);

        Assert.True(app.Settings.Import(app.Settings.ReadImport(file).Import!).IsSaved);
        app.Settle();

        var run = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.Equal("true", Checked(run));
    }

    private static string Checked(PageRun run) => SwitchState().Match(run.Dom).Groups[1].Value;

    [GeneratedRegex("id=\"close-to-tray-switch\"[^>]*aria-checked=\"(true|false)\"")]
    private static partial Regex SwitchState();
}
