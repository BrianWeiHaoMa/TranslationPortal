using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Start with Windows on Settings → General's On this PC card and in the tray menu, through the composed app over a
/// scratch startup key: both show the entry as Windows holds it and change it alone (State: Startup on this PC, S15),
/// say what an entry for another copy or one that cannot be read means, and show a refusal without showing it on.
/// </summary>
public sealed partial class StartWithWindowsPageTests
{
    private const string General = "nav-general";
    private const string Toggle = "start-with-windows-switch";

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1080, 720, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1920, 1009, true)]
    public void The_row_fits_with_its_note_for_another_copy(int width, int height, bool dark)
    {
        using var runKey = new ScratchRunKey();
        using var other = new ScratchFolder();
        var otherExecutable = other.File("TranslationPortal.exe");
        File.WriteAllText(otherExecutable, "");
        runKey.Write($"\"{otherExecutable}\" --tray");
        using var app = new AppRig(runKey: runKey);
        Assert.True(app.Settings.ChooseTheme(dark ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(General), Reveal(Toggle),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#start-with-windows-label"),
            FitsWithoutClipping("#start-with-windows-note"),
            ControlsFit(".on-this-pc-card", "#start-with-windows-switch"),
        ]);

        Assert.Equal("Start with Windows", run.TextOf("start-with-windows-label"));
        Assert.False(run.IsHidden("start-with-windows-note"));
        Assert.Contains(other.Path, run.TextOf("start-with-windows-note"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Startup apps", run.Dom, StringComparison.Ordinal);
        Assert.Equal("false", Checked(run));
        Assert.False(run.IsDisabled(Toggle));
    }

    [Fact]
    public void The_switch_turns_the_entry_on_and_shows_it_only_once_written_and_a_refusal_leaves_it_off()
    {
        using var runKey = new ScratchRunKey();
        using var app = new AppRig(runKey: runKey);
        app.PageLoaded();
        PageStep[] click = [.. app.Sent.Select(Deliver), Click(General), Click(Toggle)];

        var asked = Run(click);
        var intent = Assert.Single(asked.Posted.Select(text => JsonNode.Parse(text)!.AsObject()),
            message => (string?)message["type"] == WindowMessages.IntentType);
        Assert.Equal("set-start-with-windows", (string?)intent["name"]);
        Assert.Equal("true", (string?)intent["arguments"]!["on"]);
        Assert.Equal("false", Checked(asked));

        var at = app.Sent.Count;
        using (runKey.DenyReading())
        {
            app.PageSays(intent.ToJsonString());
            app.Settle();
        }

        var refused = Run([.. click, .. app.Sent.Skip(at).Select(Deliver)]);
        Assert.Equal("false", Checked(refused));
        Assert.False(refused.IsHidden("save-feedback"));
        Assert.Null(runKey.Value);

        app.PageSays(intent.ToJsonString());
        app.Settle();
        Assert.Equal($"\"{runKey.Executable}\" --tray", runKey.Value);
        var saved = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.Equal("true", Checked(saved));
    }

    [Fact]
    public void An_entry_that_cannot_be_read_is_said_and_not_offered_on_the_card_or_in_the_tray()
    {
        using var runKey = new ScratchRunKey();
        using var app = new AppRig(runKey: runKey);
        using var denied = runKey.DenyReading();
        app.PageLoaded();

        var run = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.True(run.IsDisabled(Toggle));
        Assert.Contains("could not read", run.TextOf("start-with-windows-note"), StringComparison.Ordinal);

        var item = Assert.Single(OnWindow(app, () => TrayMenu.ItemsFor(app.Host.LatestView, app.Host.WindowsStartup!.Read())),
            entry => entry.Text == TrayMenu.StartWithWindowsText);
        Assert.Equal(TrayMenuAct.None, item.Act);
    }

    [Fact]
    public void The_tray_turns_it_on_and_off_and_the_card_follows()
    {
        using var runKey = new ScratchRunKey();
        using var app = new AppRig(runKey: runKey);
        app.PageLoaded();

        var off = TrayItem(app);
        Assert.False(off.Checked);
        Assert.Equal(StartupIntents.StartWithWindows(true).Arguments, off.Intent!.Arguments);

        var answered = Ask(app, off.Intent);
        Assert.True(answered.Accepted);
        Assert.Equal($"\"{runKey.Executable}\" --tray", runKey.Value);
        Assert.True(TrayItem(app).Checked);
        Assert.Equal("true", Checked(Run([.. app.Sent.Select(Deliver), Click(General)])));

        Assert.True(Ask(app, TrayItem(app).Intent!).Accepted);
        Assert.Null(runKey.Value);
        Assert.Equal("false", Checked(Run([.. app.Sent.Select(Deliver), Click(General)])));
    }

    private static TrayMenuItem TrayItem(AppRig app) => OnWindow(app, () =>
        TrayMenu.ItemsFor(app.Host.LatestView, app.Host.WindowsStartup!.Read()).Single(item => item.Text == TrayMenu.StartWithWindowsText));

    private static T OnWindow<T>(AppRig app, Func<T> read)
    {
        T value = default!;
        app.WindowThread.Run(() => value = read());
        return value;
    }

    private static IntentAnswer Ask(AppRig app, Intent intent)
    {
        IntentAnswer? answer = null;
        app.WindowThread.Run(() => app.Host.AskFromTray(intent, given => answer = given));
        app.Settle();
        return answer!;
    }

    private static string Checked(PageRun run) => SwitchState().Match(run.Dom).Groups[1].Value;

    [GeneratedRegex("id=\"start-with-windows-switch\"[^>]*aria-checked=\"(true|false)\"")]
    private static partial Regex SwitchState();
}
