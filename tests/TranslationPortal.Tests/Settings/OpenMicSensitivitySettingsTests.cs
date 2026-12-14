using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// Open mic sensitivity as saved (G9, G23, G31): Low, Normal or High, normal until the user changes it, kept across a
/// restart and carried by an export; absent in an earlier build's file, where it reads as normal; any other value refused
/// as a file this build cannot read. The build that adds it refuses nothing earlier and is refused by the build before it,
/// and an import says it apart from every other choice.
/// </summary>
public sealed class OpenMicSensitivitySettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Theory]
    [InlineData(OpenMicSensitivity.Low, "low")]
    [InlineData(OpenMicSensitivity.High, "high")]
    [InlineData(OpenMicSensitivity.Normal, "normal")]
    public void Each_stop_survives_a_restart_as_its_stored_name(OpenMicSensitivity sensitivity, string stored)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.Equal(OpenMicSensitivity.Normal, settings.Current.OpenMicSensitivity);
        Assert.True(settings.SetOpenMicSensitivity(OpenMicSensitivity.High == sensitivity ? OpenMicSensitivity.Low : OpenMicSensitivity.High).IsSaved);
        Assert.True(settings.SetOpenMicSensitivity(sensitivity).IsSaved);

        Assert.Equal(sensitivity, SettingsStore.Open(data.Path).Current.OpenMicSensitivity);
        var saved = JsonNode.Parse(File.ReadAllBytes(Path.Combine(data.Path, SettingsStore.FileName)))!;
        Assert.Equal(stored, (string?)saved["openMicSensitivity"]);
        Assert.Equal("0.11.0", (string?)saved["version"]);
    }

    [Fact]
    public void A_save_that_cannot_be_written_changes_neither_the_file_nor_the_running_choice()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetOpenMicSensitivity(OpenMicSensitivity.Low).IsSaved);
        var path = Path.Combine(data.Path, SettingsStore.FileName);
        var before = File.ReadAllBytes(path);

        using (data.DenyCreatingFiles())
        {
            Assert.False(settings.SetOpenMicSensitivity(OpenMicSensitivity.High).IsSaved);
        }

        Assert.Equal(OpenMicSensitivity.Low, settings.Current.OpenMicSensitivity);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void An_export_carries_it_to_another_pc_and_the_build_before_it_refuses_the_file()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetOpenMicSensitivity(OpenMicSensitivity.High).IsSaved);
        var file = elsewhere.File("tuned.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Assert.True(other.SetOpenMicSensitivity(OpenMicSensitivity.Low).IsSaved);
        var reading = other.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.Equal(
            ["Settings | Open mic sensitivity | Low | High"],
            SettingsComparison.Differences(other.Current, reading.Import!.Document, _ => "").Select(row => $"{row.Group} | {row.Label} | {row.Before} | {row.After}"));
        Assert.True(other.Import(reading.Import!).IsSaved);
        Assert.Equal(OpenMicSensitivity.High, other.Current.OpenMicSensitivity);
        Assert.Equal(OpenMicSensitivity.High, SettingsStore.Open(otherPc.Path).Current.OpenMicSensitivity);

        // The build before it would drop the choice, so it refuses the file as written by a later version (G31).
        Assert.Equal(new Version(0, 11, 0), SettingsStore.BuildVersion);
        var refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 10, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.10.0")]
    [InlineData("0.1.0")]
    public void An_earlier_builds_files_without_it_read_as_normal(string version)
    {
        var earlier = new JsonObject { ["version"] = version, ["theme"] = "dark", ["openMicPauseMilliseconds"] = 1200 };
        var decoded = SettingsExportFile.Decode(SettingsImportTests.Seal(earlier), SettingsStore.BuildVersion);
        Assert.Equal(OpenMicSensitivity.Normal, decoded.OpenMicSensitivity);

        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetOpenMicSensitivity(OpenMicSensitivity.Low).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var reading = settings.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        Assert.Equal(OpenMicSensitivity.Normal, settings.Current.OpenMicSensitivity);
        Assert.Equal((ThemeChoice.Dark, 1200), (settings.Current.Theme, settings.Current.OpenMicPauseMilliseconds));

        File.WriteAllText(Path.Combine(data.Path, SettingsStore.FileName), earlier.ToJsonString());
        Assert.Equal(OpenMicSensitivity.Normal, SettingsStore.Open(data.Path).Current.OpenMicSensitivity);
    }

    [Theory]
    [InlineData("\"Normal\"")]
    [InlineData("\"loud\"")]
    [InlineData("\" high\"")]
    [InlineData("\"\"")]
    [InlineData("1")]
    [InlineData("null")]
    [InlineData("true")]
    public void Any_other_value_is_a_file_this_build_cannot_read_and_changes_nothing(string value)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetOpenMicSensitivity(OpenMicSensitivity.High).IsSaved);
        var path = Path.Combine(data.Path, SettingsStore.FileName);
        var damaged = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        damaged["openMicSensitivity"] = JsonNode.Parse(value);
        File.WriteAllText(path, damaged.ToJsonString());
        var before = File.ReadAllBytes(path);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
        Assert.Equal(before, File.ReadAllBytes(path));

        var file = elsewhere.File("damaged.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(damaged));
        Assert.NotNull(settings.ReadImport(file).Refusal);
        Assert.Equal(OpenMicSensitivity.High, settings.Current.OpenMicSensitivity);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void A_stop_that_is_not_offered_is_refused_and_saves_nothing(int stop)
    {
        var settings = SettingsStore.Open(data.Path);

        Assert.False(settings.SetOpenMicSensitivity((OpenMicSensitivity)stop).IsSaved);
        Assert.False(File.Exists(Path.Combine(data.Path, SettingsStore.FileName)));
        Assert.Equal(OpenMicSensitivity.Normal, settings.Current.OpenMicSensitivity);
    }
}
