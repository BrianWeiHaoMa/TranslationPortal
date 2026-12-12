using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings → General's Window card and On this PC card in the shipped page, through the composed app and headless Edge:
/// Keep running when I close the window sits in its own Window card outside On this PC (which holds only the two PC-only
/// rows), takes pointer and Space presses, shows only the saved choice, and exports and imports unchanged (G23, G31).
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
    public void Keep_running_sits_in_its_own_Window_card_outside_On_this_PC_before_About_and_fits(int width, int height, bool dark)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(dark ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(General), Reveal(Toggle),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#window-card-title"),
            FitsWithoutClipping("#close-to-tray-label"),
            FitsWithoutClipping("#on-this-pc-title"),
            ControlsFit(".window-card", "#close-to-tray-switch"),
            ControlsFit(".on-this-pc-card", ".switch-track"),
            Inspect(true),
        ], """
            function inspectPage() {
              const windowCard = document.querySelector('.window-card');
              const onThisPc = document.querySelector('.on-this-pc-card');
              const toggle = document.getElementById('close-to-tray-switch');
              if (!windowCard || !windowCard.contains(toggle)) {
                throw new Error('#close-to-tray-switch is not inside .window-card');
              }
              if (!onThisPc || onThisPc.contains(toggle)) {
                throw new Error('#close-to-tray-switch is still inside .on-this-pc-card');
              }
              if (/this pc only/i.test(windowCard.textContent)) {
                throw new Error('.window-card claims This PC only');
              }
              const pcRows = [...onThisPc.querySelectorAll('.toggle-row')];
              if (pcRows.length !== 2) {
                throw new Error('Expected 2 rows in .on-this-pc-card, found ' + pcRows.length);
              }
              for (const row of pcRows) {
                if (!row.textContent.includes('This PC only · not included in exports')) {
                  throw new Error('An On this PC row stopped saying it stays on this PC: ' + row.textContent);
                }
              }
            }
            """);

        Assert.Equal("Window", run.TextOf("window-card-title"));
        Assert.Equal("On this PC", run.TextOf("on-this-pc-title"));
        Assert.Equal("Keep running when I close the window", run.TextOf("close-to-tray-label"));
        var columns = run.Dom.IndexOf("general-columns", StringComparison.Ordinal);
        var windowCard = run.Dom.IndexOf("id=\"window-card-title\"", StringComparison.Ordinal);
        var onThisPc = run.Dom.IndexOf("id=\"on-this-pc-title\"", StringComparison.Ordinal);
        var about = run.Dom.IndexOf("id=\"about-title\"", StringComparison.Ordinal);
        Assert.True(columns >= 0 && columns < windowCard && windowCard < onThisPc && onThisPc < about,
            "Expected card order: columns < Window < On this PC < About.");
        Assert.Equal("false", Checked(run));
        Assert.False(run.IsDisabled(Toggle));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_switch_toggles_by_real_pointer_and_by_Space_outside_On_this_PC(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(General);
            page.Evaluate<bool>("document.getElementById('close-to-tray-switch').scrollIntoView({ block: 'center' }); true");
            Assert.False(page.Evaluate<bool>("document.querySelector('.on-this-pc-card').contains(document.getElementById('close-to-tray-switch'))"));

            // Real pointer press toggles false -> true.
            page.ClickId(Toggle);
            var first = Assert.Single(page.Intents());
            var firstJson = JsonNode.Parse(first)!;
            Assert.Equal("set-close-to-tray", (string?)firstJson["name"]);
            Assert.Equal("true", (string?)firstJson["arguments"]!["value"]);
            var beforeFirst = app.Sent.Count;
            app.PageSays(first);
            Assert.True(SpinWait.SpinUntil(() => app.Settings.Current.CloseToTray, EventWait.Limit));
            app.Settle();
            foreach (var message in app.Sent.Skip(beforeFirst))
            {
                page.Deliver(message);
            }

            Assert.Equal("true", page.Evaluate<string>("document.getElementById('close-to-tray-switch').getAttribute('aria-checked')"));

            // Real Space press while focused toggles true -> false.
            Assert.Equal(Toggle, page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.KeyWithText(" ", 32, " ");
            var intents = page.Intents();
            Assert.Equal(2, intents.Length);
            var secondJson = JsonNode.Parse(intents[1])!;
            Assert.Equal("set-close-to-tray", (string?)secondJson["name"]);
            Assert.Equal("false", (string?)secondJson["arguments"]!["value"]);
            var beforeSecond = app.Sent.Count;
            app.PageSays(intents[1]);
            Assert.True(SpinWait.SpinUntil(() => !app.Settings.Current.CloseToTray, EventWait.Limit));
            app.Settle();
            foreach (var message in app.Sent.Skip(beforeSecond))
            {
                page.Deliver(message);
            }

            Assert.Equal("false", page.Evaluate<string>("document.getElementById('close-to-tray-switch').getAttribute('aria-checked')"));
            return true;
        });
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
