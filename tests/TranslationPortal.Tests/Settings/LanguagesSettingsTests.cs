using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// A profile and a voice in a language only the cloud engine offers are saved like any other (G4, G23, G31): by their
/// short codes in <c>settings.json</c> and export files, the same after a restart and after an export and an import. The
/// document carries this build's version, which an earlier build refuses, and a file written before them reads as it did.
/// </summary>
public sealed class LanguagesSettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void A_Korean_profile_and_Geminis_voice_for_Korean_are_the_same_after_a_restart_and_after_an_export_and_an_import()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "Friends from Seoul.").IsSaved);
        Assert.True(settings.CreateProfile("Rio", Language.BrazilianPortuguese, Language.Italian, "").IsSaved);
        Assert.True(settings.CreateProfile("Hong Kong and Manila", Language.Cantonese, Language.Filipino, "").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Gemini, Language.Korean, "Leda").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Gemini, Language.Cantonese, "Puck").IsSaved);
        var written = settings.Current;

        var saved = JsonNode.Parse(File.ReadAllText(data.File(SettingsStore.FileName)))!;
        Assert.Equal("ko", (string?)saved["profiles"]![0]!["userLanguage"]);
        Assert.Equal("pt", (string?)saved["profiles"]![1]!["userLanguage"]);
        Assert.Equal("it", (string?)saved["profiles"]![1]!["callLanguage"]);
        Assert.Equal("yue", (string?)saved["profiles"]![2]!["userLanguage"]);
        Assert.Equal("fil", (string?)saved["profiles"]![2]!["callLanguage"]);
        Assert.Equal("Leda", (string?)saved["voices"]!["gemini"]!["ko"]);
        Assert.Equal("Puck", (string?)saved["voices"]!["gemini"]!["yue"]);

        AssertSameLanguagesAndVoices(written, SettingsStore.Open(data.Path).Current);

        var file = elsewhere.File("languages.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        AssertSameLanguagesAndVoices(written, target.Current);
        AssertSameLanguagesAndVoices(written, SettingsStore.Open(otherPc.Path).Current);
    }

    [Fact]
    public void This_builds_export_is_refused_by_the_build_before_the_new_languages()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "").IsSaved);
        var file = elsewhere.File("new.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        Assert.Equal(new Version(0, 11, 0), SettingsStore.BuildVersion);
        Assert.Equal("0.11.0", (string?)JsonNode.Parse(File.ReadAllText(data.File(SettingsStore.FileName)))!["version"]);
        var refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 6, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);

        // The build before the clear-memory hotkey refuses it too, rather than dropping an assigned key (G31).
        refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 8, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);

        // The build before the replay hotkey refuses it too (G31).
        refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 9, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_settings_json_and_an_export_written_before_the_new_languages_read_as_they_did()
    {
        var earlier = new JsonObject
        {
            ["version"] = "0.5.0",
            ["profiles"] = new JsonArray(new JsonObject
            {
                ["id"] = "p1",
                ["name"] = "Apex",
                ["userLanguage"] = "ja",
                ["callLanguage"] = "en",
                ["context"] = "Casual.",
            }),
            ["selectedProfile"] = "p1",
            ["engine"] = "gemini",
            ["voices"] = new JsonObject { ["gemini"] = new JsonObject { ["en"] = "Puck" }, ["local"] = new JsonObject { ["zh"] = "zf_xiaoni" } },
        };
        File.WriteAllText(data.File(SettingsStore.FileName), earlier.ToJsonString());

        var opened = SettingsStore.Open(data.Path).Current;
        AssertEarlier(opened);

        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsExportFile.Encode(opened with { Version = new Version(0, 5, 0) }));
        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        AssertEarlier(target.Current);
    }

    private static void AssertEarlier(SettingsDocument document)
    {
        var profile = Assert.Single(document.Profiles);
        Assert.Equal(("Apex", Language.Japanese, Language.English, "Casual."), (profile.Name, profile.UserLanguage, profile.CallLanguage, profile.Context));
        Assert.Equal("p1", document.SelectedProfileId);
        Assert.Equal(EngineName.Gemini, document.Engine);
        Assert.Equal("Puck", document.VoiceFor(EngineName.Gemini, Language.English));
        Assert.Equal("zf_xiaoni", document.VoiceFor(EngineName.Local, Language.MandarinChinese));
        Assert.Equal(2, document.Voices.Count);
    }

    private static void AssertSameLanguagesAndVoices(SettingsDocument expected, SettingsDocument actual)
    {
        Assert.Equal(
            expected.Profiles.Select(profile => (profile.Id, profile.Name, profile.UserLanguage, profile.CallLanguage, profile.Context)),
            actual.Profiles.Select(profile => (profile.Id, profile.Name, profile.UserLanguage, profile.CallLanguage, profile.Context)));
        Assert.Equal(expected.SelectedProfileId, actual.SelectedProfileId);
        Assert.Equal(expected.Voices.OrderBy(voice => voice.Key.Engine).ThenBy(voice => voice.Key.Language),
            actual.Voices.OrderBy(voice => voice.Key.Engine).ThenBy(voice => voice.Key.Language));
        Assert.Equal(SettingsJson.Write(expected with { Version = SettingsStore.BuildVersion }), SettingsJson.Write(actual));
    }
}
