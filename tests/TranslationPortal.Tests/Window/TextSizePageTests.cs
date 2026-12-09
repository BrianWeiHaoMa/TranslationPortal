using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Appearance's text size on the page: three sizes in one Tab stop, the saved one marked, arrows that move and choose,
/// one save asked per choice, the saved size kept on a refusal (State: Settings), and Export and import still within one
/// scroll of General's top at the smallest window.
/// </summary>
public sealed partial class TextSizePageTests
{
    private static readonly string[] Sizes = ["text-size-100", "text-size-125", "text-size-150"];

    private static List<JsonObject> Intents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.IntentType)];

    private static string? Attribute(PageRun page, string id, string name)
    {
        var tag = Regex.Match(page.Dom, $"<\\w+[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>");
        Assert.True(tag.Success, $"No element #{id}.");
        var value = Regex.Match(tag.Value, $"\\s{Regex.Escape(name)}=\"([^\"]*)\"");
        return value.Success ? value.Groups[1].Value : null;
    }

    private static void AssertChosen(PageRun page, string chosen)
    {
        foreach (var id in Sizes)
        {
            Assert.Equal(id == chosen ? "true" : "false", Attribute(page, id, "aria-checked"));
            Assert.Equal(id == chosen ? "0" : "-1", Attribute(page, id, "tabindex"));
        }
    }

    [Fact]
    public void The_saved_size_is_the_one_tab_stop_and_arrows_move_and_choose()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTextSize(TextSize.Larger).IsSaved);
        app.PageLoaded();
        app.Settle();
        PageStep[] general = [.. app.Sent.Select(Deliver), Click("nav-general")];

        var shown = Run(general);
        AssertChosen(shown, "text-size-125");
        Assert.Equal("Text size", shown.TextOf("text-size-label"));
        Assert.Equal("100%125%150%", Regex.Replace(shown.TextOf("text-size-choices"), "<[^>]*>", ""));

        var right = Run([.. general, FocusId("text-size-125"), PressKey("text-size-125", "ArrowRight")]);
        Assert.Equal("text-size-150", right.FocusedId);
        Assert.Equal("150", (string?)Assert.Single(Intents(right))["arguments"]!["textSize"]);
        foreach (var id in Sizes)
        {
            Assert.Equal(id == "text-size-125" ? "true" : "false", Attribute(right, id, "aria-checked"));
        }

        // While its save waits, the group's one Tab stop is the size being saved, so Tab out and back returns to it.
        Assert.Equal(["text-size-150"], Sizes.Where(id => Attribute(right, id, "tabindex") == "0" && !right.IsDisabled(id)));

        var home = Run([.. general, FocusId("text-size-125"), PressKey("text-size-125", "Home")]);
        Assert.Equal("text-size-100", home.FocusedId);
        var homeIntent = Assert.Single(Intents(home));
        Assert.Equal("choose-text-size", (string?)homeIntent["name"]);
        Assert.Equal("100", (string?)homeIntent["arguments"]!["textSize"]);

        // A second arrow while the first save is waiting asks nothing more; the saved size stays chosen.
        var twice = Run([.. general, FocusId("text-size-125"), PressKey("text-size-125", "ArrowLeft"), PressKey("text-size-100", "ArrowLeft")]);
        Assert.Single(Intents(twice));
        Assert.Equal("text-size-100", twice.FocusedId);

        // Choosing the saved size asks nothing.
        Assert.Empty(Intents(Run([.. general, Click("text-size-125")])));
    }

    [Fact]
    public void A_refused_save_keeps_the_saved_size_and_an_accepted_one_marks_the_new_size()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.Settle();
        var loaded = app.Sent.Count;
        PageStep[] pick = [.. app.Sent.Select(Deliver), Click("nav-general"), Click("text-size-150")];
        var asking = Run(pick);
        var intent = Assert.Single(Intents(asking));
        Assert.Equal("150", (string?)intent["arguments"]!["textSize"]);
        Assert.Equal("true", Attribute(asking, "text-size-100", "aria-checked"));
        Assert.Equal("false", Attribute(asking, "text-size-150", "aria-checked"));

        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(intent.ToJsonString());
            app.Settle();
        }

        var refused = Run([.. pick, .. app.Sent.Skip(loaded).Select(Deliver)]);
        AssertChosen(refused, "text-size-100");
        Assert.False(refused.IsDisabled("text-size-150"));
        Assert.Contains("could not be saved", refused.TextOf("save-feedback"), StringComparison.Ordinal);

        intent["id"] = 900;
        app.PageSays(intent.ToJsonString());
        app.Settle();
        var accepted = Run([.. app.Sent.Select(Deliver), Click("nav-general")]);
        AssertChosen(accepted, "text-size-150");
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void At_the_smallest_window_Appearance_fits_and_Export_and_import_is_within_one_scroll(ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), Click("nav-general"),
            NoHorizontalOverflow(), FitsWithoutClipping(".appearance-card"), ControlsFit(".text-size-choices", ".seg"),
            Inspect(true),
        ], """
            function inspectPage() {
              const page = document.getElementById('general-page');
              const top = page.getBoundingClientRect().top;
              const card = document.getElementById('export-settings').getBoundingClientRect();
              if (card.bottom - top > 2 * page.clientHeight) throw Error('Export sits ' + (card.bottom - top) + ' px down a ' + page.clientHeight + ' px page');
              for (const id of ['text-size-100', 'text-size-125', 'text-size-150']) {
                const box = document.getElementById(id).getBoundingClientRect();
                if (box.width < 44 || box.height < 30) throw Error(id + ' is ' + box.width + ' x ' + box.height);
              }
            }
            """);
    }
}
