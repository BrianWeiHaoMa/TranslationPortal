using System.Text.Json;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>The stored theme choice: matching Windows until the user chooses light or dark, and kept like every other choice (G32, G23, G31).</summary>
public sealed class ThemeSettingsTests
{
    [Fact]
    public void A_fresh_data_folder_holds_matching_Windows_and_writes_nothing()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);

        Assert.Equal(ThemeChoice.MatchWindows, settings.Current.Theme);
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void A_document_written_before_the_theme_existed_reads_as_matching_Windows_and_keeps_its_choices()
    {
        using var folder = new ScratchFolder();
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {
                "version": "0.1.1",
                "engine": "gemini",
                "modeSoundsSilenced": true,
                "recentConversationLength": 3
            }
            """);
        var settings = SettingsStore.Open(folder.Path);
        var earlier = settings.Current;
        Assert.Equal(ThemeChoice.MatchWindows, earlier.Theme);
        Assert.Equal(3, earlier.RecentConversationLength);

        Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);

        var expected = earlier with { Version = SettingsStore.BuildVersion, Theme = ThemeChoice.Dark };
        Assert.Equivalent(expected, SettingsStore.Open(folder.Path).Current, strict: true);
    }

    [Theory]
    [InlineData(ThemeChoice.Light, "light")]
    [InlineData(ThemeChoice.Dark, "dark")]
    [InlineData(ThemeChoice.MatchWindows, "match-windows")]
    public void Each_choice_is_saved_by_name_and_read_back(ThemeChoice choice, string name)
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved);

        Assert.True(settings.ChooseTheme(choice).IsSaved);

        using var saved = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equal(name, saved.RootElement.GetProperty("theme").GetString());
        Assert.Equal(choice, SettingsStore.Open(folder.Path).Current.Theme);
    }

    [Theory]
    [InlineData("\"blue\"")]
    [InlineData("\"Light\"")]
    [InlineData("1")]
    [InlineData("null")]
    public void A_theme_this_build_cannot_name_makes_the_document_unreadable(string value)
    {
        using var folder = new ScratchFolder();
        File.WriteAllText(folder.File(SettingsStore.FileName), $$"""{"version": "{{SettingsStore.BuildVersion}}", "theme": {{value}}}""");

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(folder.Path));
    }

    [Fact]
    public void The_build_that_stores_the_theme_is_later_than_every_build_before_it()
    {
        // 0.1.1 was the last build without the field: it must refuse a document this build wrote (G31).
        Assert.True(SettingsStore.BuildVersion > new Version(0, 1, 1));
    }
}
