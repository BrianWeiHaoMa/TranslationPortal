using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Window.ProfileIntentTests;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The page's profile saves carry an optional voice style (G16) whose limit the view states (L6), and an import says
/// each style it would replace (G31).
/// </summary>
public sealed class ProfileVoiceStyleIntentTests
{
    [Fact]
    public void The_view_states_the_limit_and_each_profiles_style_as_saved()
    {
        using var app = new AppRig();
        app.PageLoaded();

        Assert.True(Ask(app, 901, "create-profile", Styled(Fields("Styled", "ja", "en", ""), "  calm  ")));
        Assert.True(Ask(app, 902, "create-profile", Fields("Plain", "ja", "en", "")));

        var profiles = app.View["profiles"]!;
        Assert.Equal(SettingsRules.MaxVoiceStyleLength, (int)profiles["voiceStyleLimit"]!);
        Assert.Equal(["calm", ""], profiles["items"]!.AsArray().Select(item => (string?)item!["voiceStyle"]));
    }

    [Fact]
    public void An_edit_without_a_style_keeps_the_saved_one_and_one_with_a_style_replaces_it()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Ask(app, 901, "create-profile", Styled(Fields("Styled", "ja", "en", ""), "whispering")));
        var id = app.Settings.Current.Profiles[^1].Id;

        // An edit as callers that never send a style make it: the saved style stays.
        Assert.True(Ask(app, 902, "edit-profile", Fields("Renamed", "ja", "en", "Context.", id)));
        Assert.Equal("whispering", app.Settings.Current.FindProfile(id)!.VoiceStyle);

        Assert.True(Ask(app, 903, "edit-profile", Styled(Fields("Renamed", "ja", "en", "Context.", id), "shouting")));
        Assert.Equal("shouting", app.Settings.Current.FindProfile(id)!.VoiceStyle);

        Assert.True(Ask(app, 904, "edit-profile", Styled(Fields("Renamed", "ja", "en", "Context.", id), "")));
        Assert.Equal("", app.Settings.Current.FindProfile(id)!.VoiceStyle);
    }

    [Fact]
    public void A_duplicate_carries_the_style_it_is_sent_after_its_source()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Ask(app, 901, "create-profile", Styled(Fields("Source", "ja", "en", ""), "bright")));
        var source = app.Settings.Current.Profiles[^1].Id;
        var duplicate = Styled(Fields("Source (copy)", "ja", "en", ""), "bright");
        duplicate["afterId"] = source;

        Assert.True(Ask(app, 902, "create-profile", duplicate));

        var profiles = app.Settings.Current.Profiles;
        var index = profiles.FindIndex(profile => profile.Id == source);
        Assert.Equal("bright", profiles[index + 1].VoiceStyle);
    }

    [Fact]
    public void A_style_over_the_limit_a_line_break_or_an_unknown_argument_is_refused()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Ask(app, 901, "create-profile", Styled(Fields("Full", "ja", "en", ""), new string('a', 100))));
        var before = app.Settings.Current;

        Assert.False(Ask(app, 902, "create-profile", Styled(Fields("Over", "ja", "en", ""), new string('a', 101))));
        Assert.False(Ask(app, 903, "create-profile", Styled(Fields("Break", "ja", "en", ""), "\ncalm")));
        Assert.False(Ask(app, 904, "create-profile", Styled(Fields("Separator", "ja", "en", ""), "calm\u2028")));
        var unknown = Fields("Unknown", "ja", "en", "");
        unknown["voiceStyles"] = "calm";
        Assert.False(Ask(app, 905, "create-profile", unknown));
        var both = Styled(Fields("Both", "ja", "en", ""), "calm");
        both["extra"] = "x";
        Assert.False(Ask(app, 906, "create-profile", both));
        var edit = Fields("Full", "ja", "en", "", before.Profiles[^1].Id);
        edit["tone"] = "calm";
        Assert.False(Ask(app, 907, "edit-profile", edit));

        Assert.Same(before, app.Settings.Current);
    }

    [Fact]
    public void An_import_says_each_style_it_adds_changes_or_removes_beside_its_other_changes()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion) with
        {
            Profiles =
            [
                new Profile("a", "Adds", Language.Japanese, Language.English, "", ""),
                new Profile("c", "Changes", Language.Japanese, Language.English, "", "calm"),
                new Profile("r", "Removes", Language.Japanese, Language.English, "", "slow"),
                new Profile("k", "Keeps", Language.Japanese, Language.English, "", "same"),
            ],
        };
        var file = saved with
        {
            Profiles =
            [
                saved.Profiles[0] with { VoiceStyle = "bright" },
                saved.Profiles[1] with { VoiceStyle = "shouting" },
                saved.Profiles[2] with { VoiceStyle = "" },
                saved.Profiles[3],
            ],
            Theme = ThemeChoice.Dark,
        };

        var rows = SettingsComparison.Differences(saved, file, hotkey => hotkey.ToString()!)
            .Select(row => $"{row.Group} | {row.Label} | {row.Before} | {row.After}").ToList();

        Assert.Contains("Profiles | Adds | No voice style | Voice style “bright”", rows);
        Assert.Contains("Profiles | Changes | Voice style “calm” | Voice style “shouting”", rows);
        Assert.Contains("Profiles | Removes | Voice style “slow” | No voice style", rows);
        Assert.DoesNotContain(rows, row => row.Contains("Keeps", StringComparison.Ordinal));
        Assert.Contains(rows, row => row.StartsWith("Settings | Theme |", StringComparison.Ordinal));
        Assert.Equal(4, rows.Count);
    }

    [Fact]
    public void An_import_says_the_style_of_a_profile_it_adds()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion) with
        {
            Profiles = [new Profile("w", "Work", Language.Japanese, Language.English, "", "quiet")],
        };
        var file = saved with
        {
            Profiles = [new Profile("f", "Friends", Language.Japanese, Language.English, "", "bright"), new Profile("p", "Plain", Language.Japanese, Language.English, "")],
        };

        var rows = SettingsComparison.Differences(saved, file, hotkey => hotkey.ToString()!)
            .Select(row => $"{row.Label} | {row.Before} | {row.After}").ToList();

        Assert.Contains("Friends | Not on this PC | Added, Japanese to English · Voice style “bright”", rows);
        Assert.Contains("Plain | Not on this PC | Added, Japanese to English", rows);
        Assert.Contains("Work | Japanese to English | Deleted", rows);
    }

    private static JsonObject Styled(JsonObject fields, string style)
    {
        fields["voiceStyle"] = style;
        return fields;
    }
}
