using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ThemePage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The theme through the composed app driven as the page: it matches Windows' app colour mode until the user chooses
/// light or dark, follows a reported change of that mode while matching, and the choice is saved like every other
/// (G32, G23, the G32 entry, State <i>Settings</i>).
/// </summary>
public sealed class ThemeTests
{
    [Fact]
    public void A_fresh_start_matches_Windows_follows_its_changes_keeps_a_chosen_theme_and_follows_again_once_set_back_to_matching()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        Assert.Equal(("dark", "match-windows"), Shown(app));

        app.ColourMode.Report(isDark: false);
        Assert.Equal(("light", "match-windows"), Shown(app));
        app.ColourMode.Report(isDark: true);
        Assert.Equal(("dark", "match-windows"), Shown(app));
        // Neither the start nor Windows' changes saved anything: matching stays the choice.
        Assert.False(File.Exists(Path.Combine(app.Settings.Folder, SettingsStore.FileName)));

        Assert.True(Accepted(Choose(app, "light", id: 1)));
        Assert.Equal(("light", "light"), Shown(app));
        Assert.Equal(ThemeChoice.Light, app.Settings.Current.Theme);
        app.ColourMode.Report(isDark: true);
        app.ColourMode.Report(isDark: false);
        app.ColourMode.Report(isDark: true);
        Assert.Equal(("light", "light"), Shown(app));

        Assert.True(Accepted(Choose(app, "dark", id: 2)));
        app.ColourMode.Report(isDark: false);
        Assert.Equal(("dark", "dark"), Shown(app));

        Assert.True(Accepted(Choose(app, "match-windows", id: 3)));
        Assert.Equal(("light", "match-windows"), Shown(app));
        app.ColourMode.Report(isDark: true);
        Assert.Equal(("dark", "match-windows"), Shown(app));
    }

    [Fact]
    public void A_reported_change_while_no_page_listens_reaches_the_next_page_to_load()
    {
        using var app = new AppRig(pageConnected: false);
        app.ColourMode.Report(isDark: true);
        app.ConnectPage();
        app.PageLoaded();
        Assert.Equal(("dark", "match-windows"), Shown(app));

        app.PageFails();
        app.ColourMode.Report(isDark: false);
        app.PageLoaded();
        Assert.Equal(("light", "match-windows"), Shown(app));
    }

    [Fact]
    public void The_choice_is_in_effect_after_a_restart_over_the_same_data_folder()
    {
        using var storage = new ScratchFolder();
        using (var first = new AppRig(storage: storage))
        {
            first.PageLoaded();
            Assert.True(Accepted(Choose(first, "light", id: 1)));
        }

        using var app = new AppRig(storage: storage, beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        Assert.Equal(("light", "light"), Shown(app));
        app.ColourMode.Report(isDark: false);
        app.ColourMode.Report(isDark: true);
        Assert.Equal(("light", "light"), Shown(app));
    }

    [Fact]
    public void A_save_that_fails_leaves_the_theme_as_it_was_and_the_window_says_it_was_not_saved()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        var before = app.Settings.Current;

        SaveAnswer answer;
        using (app.DenyCreatingSettingsFiles())
        {
            answer = new(Choose(app, "light", id: 1));
        }

        Assert.False(answer.Accepted);
        Assert.Contains("could not be saved", answer.Reason, StringComparison.Ordinal);
        Assert.Same(before, app.Settings.Current);
        Assert.Equal(("dark", "match-windows"), Shown(app));
        var feedback = app.Sent.Last(text => text.Contains("\"save-feedback\"", StringComparison.Ordinal));
        Assert.Contains("could not be saved", feedback, StringComparison.Ordinal);
        // Still matching: the failed save fixed nothing.
        app.ColourMode.Report(isDark: false);
        Assert.Equal(("light", "match-windows"), Shown(app));
    }

    [Theory]
    [InlineData("blue")]
    [InlineData("")]
    [InlineData("Light")]
    public void A_choice_that_is_not_one_of_the_three_is_refused_and_nothing_is_saved(string choice)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var before = app.Settings.Current;

        var answer = new SaveAnswer(Choose(app, choice, id: 1));

        Assert.False(answer.Accepted);
        Assert.EndsWith("The change was not saved.", answer.Reason, StringComparison.Ordinal);
        Assert.Same(before, app.Settings.Current);
        Assert.Equal(("light", "match-windows"), Shown(app));
    }

    [Fact]
    public void The_theme_follows_a_choice_saved_by_another_route_without_an_intent_of_its_own()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.Equal(("light", "match-windows"), Shown(app));

        Assert.True(app.Settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        Assert.Equal(("dark", "dark"), Shown(app));
        Assert.True(app.Settings.ChooseTheme(ThemeChoice.MatchWindows).IsSaved);
        Assert.Equal(("light", "match-windows"), Shown(app));
    }

    private static bool Accepted(System.Text.Json.Nodes.JsonObject answer) => (bool)answer["accepted"]!;

    private sealed record SaveAnswer(bool Accepted, string Reason)
    {
        public SaveAnswer(System.Text.Json.Nodes.JsonObject answer)
            : this((bool)answer["accepted"]!, (string?)answer["reason"] ?? "")
        {
        }
    }
}
