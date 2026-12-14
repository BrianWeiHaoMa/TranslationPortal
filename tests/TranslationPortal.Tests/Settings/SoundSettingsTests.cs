using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// The sounds' saved choices, added in 0.5.0 (G30, G23, G31): Sound effects, the three groups and the cue volume, none
/// silencing until the user chooses it; a 0.4.0 file keeps its mode-sound choice and silences nothing more; a volume
/// outside its range is refused wherever it arrives.
/// </summary>
public sealed class SoundSettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void At_first_nothing_is_silenced_and_the_volume_is_the_default()
    {
        var current = SettingsStore.Open(data.Path).Current;

        AssertNothingSilencedBeyond(current, modeSoundsSilenced: false);
        Assert.Equal(0.5, SettingsRules.DefaultCueVolume);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_0_4_0_settings_json_and_export_keep_the_mode_sound_choice_and_silence_nothing_more(bool modeSoundsSilenced)
    {
        var earlier = new JsonObject { ["version"] = "0.4.0", ["modeSoundsSilenced"] = modeSoundsSilenced, ["closeToTray"] = true };
        File.WriteAllText(data.File(SettingsStore.FileName), earlier.ToJsonString());

        var opened = SettingsStore.Open(data.Path).Current;
        AssertNothingSilencedBeyond(opened, modeSoundsSilenced);
        Assert.True(opened.CloseToTray);

        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        Assert.True(target.SetSoundEffectsSilenced(true).IsSaved);
        Assert.True(target.SetPressSoundSilenced(true).IsSaved);
        Assert.True(target.SetWarningSoundsSilenced(true).IsSaved);
        Assert.True(target.SetCueVolume(0.9).IsSaved);
        Assert.True(target.SetModeSoundsSilenced(!modeSoundsSilenced).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        AssertNothingSilencedBeyond(target.Current, modeSoundsSilenced);
        Assert.Equal(new Version(0, 11, 0), target.Current.Version);
    }

    [Fact]
    public void Each_choice_is_saved_alone_read_back_at_the_next_start_and_carried_by_an_export()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetWarningSoundsSilenced(true).IsSaved);
        Assert.True(settings.SetCueVolume(0.25).IsSaved);
        Assert.True(settings.SetSoundEffectsSilenced(true).IsSaved);
        Assert.True(settings.SetPressSoundSilenced(true).IsSaved);
        // Silencing them all, then not, leaves the group choices as they were.
        Assert.True(settings.SetSoundEffectsSilenced(false).IsSaved);

        var saved = JsonNode.Parse(File.ReadAllText(data.File(SettingsStore.FileName)))!;
        Assert.False(saved["soundEffectsSilenced"]!.GetValue<bool>());
        Assert.True(saved["pressSoundSilenced"]!.GetValue<bool>());
        Assert.True(saved["warningSoundsSilenced"]!.GetValue<bool>());
        Assert.False(saved["modeSoundsSilenced"]!.GetValue<bool>());
        Assert.Equal(0.25, saved["cueVolume"]!.GetValue<double>());

        var reopened = SettingsStore.Open(data.Path).Current;
        Assert.Equal((false, false, true, true, 0.25),
            (reopened.SoundEffectsSilenced, reopened.ModeSoundsSilenced, reopened.PressSoundSilenced, reopened.WarningSoundsSilenced, reopened.CueVolume));

        var file = elsewhere.File("sounds.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 4, 0)));
        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        Assert.Equal((false, false, true, true, 0.25),
            (target.Current.SoundEffectsSilenced, target.Current.ModeSoundsSilenced, target.Current.PressSoundSilenced,
                target.Current.WarningSoundsSilenced, target.Current.CueVolume));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.09)]
    [InlineData(1.01)]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_volume_outside_its_range_is_refused_and_changes_nothing(double volume)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetCueVolume(0.7).IsSaved);

        var result = settings.SetCueVolume(volume);

        Assert.False(result.IsSaved);
        Assert.Contains("never silent", result.Reason);
        Assert.Equal(0.7, settings.Current.CueVolume);
        Assert.Equal(0.7, SettingsStore.Open(data.Path).Current.CueVolume);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.05")]
    [InlineData("1.5")]
    [InlineData("\"loud\"")]
    [InlineData("null")]
    public void A_settings_json_or_an_export_with_a_volume_outside_its_range_is_refused_and_changes_nothing(string volume)
    {
        var text = "{\"version\": \"0.5.0\", \"cueVolume\": " + volume + "}";
        File.WriteAllText(data.File(SettingsStore.FileName), text);
        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
        Assert.Equal(text, File.ReadAllText(data.File(SettingsStore.FileName)));

        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        Assert.True(target.SetCueVolume(0.3).IsSaved);
        var file = elsewhere.File("loud.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(JsonNode.Parse(text)!));
        Assert.NotNull(target.ReadImport(file).Refusal);
        Assert.Equal(0.3, target.Current.CueVolume);
        Assert.Equal(0.3, SettingsStore.Open(otherPc.Path).Current.CueVolume);
    }

    private static void AssertNothingSilencedBeyond(SettingsDocument document, bool modeSoundsSilenced)
    {
        Assert.Equal(modeSoundsSilenced, document.ModeSoundsSilenced);
        Assert.False(document.SoundEffectsSilenced);
        Assert.False(document.PressSoundSilenced);
        Assert.False(document.WarningSoundsSilenced);
        Assert.Equal(SettingsRules.DefaultCueVolume, document.CueVolume);
    }
}
