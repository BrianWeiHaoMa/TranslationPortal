using System.Text;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// A profile's optional voice style (G16): one line of whole text of at most 100 UTF-16 code units (P6), saved with the
/// profile (G23), carried by an export, and read as none from files written before profiles held one (G31).
/// </summary>
public sealed class ProfileVoiceStyleTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        try
        {
            data.Dispose();
        }
        finally
        {
            elsewhere.Dispose();
        }
    }

    [Fact]
    public void A_style_is_saved_with_its_profile_trimmed_and_a_profile_without_one_has_none()
    {
        var settings = SettingsStore.Open(data.Path);
        var styled = settings.CreateProfile("Styled", Language.Japanese, Language.English, "", voiceStyle: "  calm and friendly  ").ProfileId!;
        var plain = settings.CreateProfile("Plain", Language.Japanese, Language.English, "").ProfileId!;

        var reopened = SettingsStore.Open(data.Path).Current;
        Assert.Equal("calm and friendly", reopened.FindProfile(styled)!.VoiceStyle);
        Assert.Equal("", reopened.FindProfile(plain)!.VoiceStyle);
    }

    [Fact]
    public void An_edit_without_a_style_keeps_the_saved_one_and_an_empty_style_removes_it()
    {
        var settings = SettingsStore.Open(data.Path);
        var id = settings.CreateProfile("Styled", Language.Japanese, Language.English, "", voiceStyle: "whispering").ProfileId!;

        Assert.True(settings.EditProfile(id, "Renamed", Language.Japanese, Language.English, "Context.").IsSaved);
        Assert.Equal("whispering", settings.Current.FindProfile(id)!.VoiceStyle);

        Assert.True(settings.EditProfile(id, "Renamed", Language.Japanese, Language.English, "Context.", "   ").IsSaved);
        Assert.Equal("", SettingsStore.Open(data.Path).Current.FindProfile(id)!.VoiceStyle);
    }

    [Fact]
    public void A_style_holds_at_most_100_code_units_and_is_never_cut()
    {
        var settings = SettingsStore.Open(data.Path);
        var hundred = new string('a', SettingsRules.MaxVoiceStyleLength);
        Assert.Equal(100, SettingsRules.MaxVoiceStyleLength);

        Assert.True(settings.CreateProfile("Full", Language.Japanese, Language.English, "", voiceStyle: hundred).IsSaved);
        // Fifty pairs are 100 code units: counted as UTF-16, as P6 says, not as 50 characters.
        Assert.True(settings.CreateProfile("Pairs", Language.Japanese, Language.English, "", voiceStyle: string.Concat(Enumerable.Repeat("😀", 50))).IsSaved);
        var before = settings.Current;

        var over = settings.CreateProfile("Over", Language.Japanese, Language.English, "", voiceStyle: hundred + "a");
        Assert.Equal(SettingsOutcome.Refused, over.Outcome);
        Assert.Contains("100", over.Reason, StringComparison.Ordinal);
        var overPairs = settings.CreateProfile("Over", Language.Japanese, Language.English, "", voiceStyle: string.Concat(Enumerable.Repeat("😀", 50)) + "a");
        Assert.Equal(SettingsOutcome.Refused, overPairs.Outcome);
        Assert.Same(before, settings.Current);
        Assert.Equal(2, SettingsStore.Open(data.Path).Current.Profiles.Count);
    }

    [Theory]
    [InlineData("\ncalm")]
    [InlineData("calm\r")]
    [InlineData("calm\0")]
    [InlineData("calm\tslow")]
    [InlineData("calm\u2028slow")]
    [InlineData(" \u2029calm")]
    [InlineData("calm{high}")]
    [InlineData("{low}calm")]
    public void A_style_with_a_line_break_control_or_half_character_is_refused_not_trimmed_away(string style)
    {
        style = WithHalfCharacters(style);
        var settings = SettingsStore.Open(data.Path);
        var id = settings.CreateProfile("Kept", Language.Japanese, Language.English, "", voiceStyle: "calm").ProfileId!;
        var before = settings.Current;

        Assert.Equal(SettingsOutcome.Refused, settings.CreateProfile("Refused", Language.Japanese, Language.English, "", voiceStyle: style).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.EditProfile(id, "Kept", Language.Japanese, Language.English, "", style).Outcome);

        Assert.Same(before, settings.Current);
        Assert.Equal("calm", SettingsStore.Open(data.Path).Current.FindProfile(id)!.VoiceStyle);
    }

    [Fact]
    public void A_settings_file_written_before_profiles_held_a_style_keeps_its_profiles_with_none()
    {
        File.WriteAllText(data.File(SettingsStore.FileName), """
            {
                "version": "0.0.1",
                "profiles": [{ "id": "p1", "name": "Earlier", "userLanguage": "ja", "callLanguage": "en", "context": "Kept." }],
                "selectedProfile": "p1"
            }
            """);

        var profile = Assert.Single(SettingsStore.Open(data.Path).Current.Profiles);

        Assert.Equal(new Profile("p1", "Earlier", Language.Japanese, Language.English, "Kept.", ""), profile);
    }

    [Fact]
    public void A_style_read_from_a_settings_file_loses_its_surrounding_spaces()
    {
        File.WriteAllText(data.File(SettingsStore.FileName), """
            {
                "version": "0.0.7",
                "profiles": [{ "id": "p1", "name": "Spaced", "userLanguage": "ja", "callLanguage": "en", "context": "", "voiceStyle": "  calm  " }]
            }
            """);

        Assert.Equal("calm", Assert.Single(SettingsStore.Open(data.Path).Current.Profiles).VoiceStyle);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("[\"calm\"]")]
    [InlineData("\"calm\\nslow\"")]
    [InlineData("\"\\ncalm\"")]
    [InlineData("\"calm\\ud800\"")]
    public void A_settings_file_whose_style_is_not_one_line_of_text_is_unreadable(string style)
    {
        File.WriteAllText(data.File(SettingsStore.FileName), $$"""
            {
                "version": "0.1.0",
                "profiles": [{ "id": "p1", "name": "Crafted", "userLanguage": "ja", "callLanguage": "en", "context": "", "voiceStyle": {{style}} }]
            }
            """);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
    }

    [Fact]
    public void A_style_over_100_code_units_in_a_settings_file_is_unreadable()
    {
        var style = new string('a', SettingsRules.MaxVoiceStyleLength + 1);
        File.WriteAllText(data.File(SettingsStore.FileName), $$"""
            {
                "version": "0.1.0",
                "profiles": [{ "id": "p1", "name": "Crafted", "userLanguage": "ja", "callLanguage": "en", "context": "", "voiceStyle": "{{style}}" }]
            }
            """);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
    }

    [Fact]
    public void An_export_carries_the_style_to_another_pc()
    {
        var settings = SettingsStore.Open(data.Path);
        var id = settings.CreateProfile("Styled", Language.Japanese, Language.English, "", voiceStyle: "bright, like a radio host").ProfileId!;
        var file = elsewhere.File("styled.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        var reading = other.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(other.Import(reading.Import!).IsSaved);

        Assert.Equal("bright, like a radio host", SettingsStore.Open(otherPc.Path).Current.FindProfile(id)!.VoiceStyle);
    }

    [Fact]
    public void An_earlier_builds_export_without_styles_is_accepted_and_its_profiles_have_none()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Here", Language.Japanese, Language.English, "", voiceStyle: "calm").IsSaved);
        var earlier = new JsonObject
        {
            ["version"] = "0.0.1",
            ["profiles"] = new JsonArray(new JsonObject
            {
                ["id"] = "p1",
                ["name"] = "Earlier",
                ["userLanguage"] = "ja",
                ["callLanguage"] = "en",
                ["context"] = "",
            }),
            ["selectedProfile"] = "p1",
        };
        var path = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(path, SettingsImportTests.Seal(earlier));

        var reading = settings.ReadImport(path);

        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        Assert.Equal("", Assert.Single(settings.Current.Profiles).VoiceStyle);
    }

    [Theory]
    [InlineData("calm\nslow")]
    [InlineData("calm\u2028")]
    [InlineData("calm{high}")]
    [InlineData(null)]
    public void A_crafted_export_whose_style_breaks_the_rules_is_refused_and_changes_nothing(string? style)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Here", Language.Japanese, Language.English, "", voiceStyle: "calm").IsSaved);
        var current = settings.Current;
        var crafted = new JsonObject
        {
            ["version"] = "0.1.0",
            ["profiles"] = new JsonArray(new JsonObject
            {
                ["id"] = "p1",
                ["name"] = "Crafted",
                ["userLanguage"] = "ja",
                ["callLanguage"] = "en",
                ["context"] = "",
                ["voiceStyle"] = style ?? new string('a', SettingsRules.MaxVoiceStyleLength + 1),
            }),
        };
        var path = elsewhere.File("crafted.tpsettings");
        // The JSON writer would replace a half character, so the file spells it as an escape, as a crafted file can.
        File.WriteAllBytes(path, SettingsImportTests.Seal(Encoding.UTF8.GetBytes(crafted.ToJsonString().Replace("{high}", "\\ud800", StringComparison.Ordinal))));

        var reading = settings.ReadImport(path);

        Assert.Null(reading.Import);
        Assert.NotNull(reading.Refusal);
        Assert.Same(current, settings.Current);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_style_edit_whose_save_fails_leaves_the_file_and_the_running_profile_as_they_were(bool denyCreate)
    {
        var settings = SettingsStore.Open(data.Path);
        var id = settings.CreateProfile("Styled", Language.Japanese, Language.English, "", voiceStyle: "calm").ProfileId!;
        var path = data.File(SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        var current = settings.Current;
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);
        handed.Clear();

        SettingsResult result;
        if (denyCreate)
        {
            using (data.DenyCreatingFiles())
            {
                result = settings.EditProfile(id, "Styled", Language.Japanese, Language.English, "", "shouting");
            }
        }
        else
        {
            // Windows refuses the move over a file held open without deletion sharing.
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                result = settings.EditProfile(id, "Styled", Language.Japanese, Language.English, "", "shouting");
            }
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Same(current, settings.Current);
        Assert.Equal("calm", settings.Current.FindProfile(id)!.VoiceStyle);
        Assert.Empty(handed);
    }

    // A half character passed as theory data reaches the test as U+FFFD, so the cases name it and it is made here.
    private static string WithHalfCharacters(string style) => style.Replace("{high}", "\uD800", StringComparison.Ordinal).Replace("{low}", "\uDC00", StringComparison.Ordinal);
}
