using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// The text size as saved (G23, G31): 100, 125 or 150 percent, kept across a restart and carried by an export; absent in
/// an earlier build's file, where it reads as the standard size; any other value refused as a file this build cannot read.
/// </summary>
public sealed class TextSizeSettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Theory]
    [InlineData(TextSize.Standard, 100)]
    [InlineData(TextSize.Larger, 125)]
    [InlineData(TextSize.Largest, 150)]
    public void Each_text_size_survives_a_restart_as_its_percent(TextSize size, int percent)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.Equal(TextSize.Standard, settings.Current.TextSize);
        Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        Assert.True(settings.ChooseTextSize(size).IsSaved);

        Assert.Equal(size, SettingsStore.Open(data.Path).Current.TextSize);
        var saved = JsonNode.Parse(File.ReadAllBytes(Path.Combine(data.Path, SettingsStore.FileName)))!;
        Assert.Equal(percent, (int)saved["textSize"]!);
    }

    [Theory]
    [InlineData(TextSize.Standard)]
    [InlineData(TextSize.Larger)]
    [InlineData(TextSize.Largest)]
    public void An_export_carries_the_text_size_to_another_pc(TextSize size)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseTextSize(size).IsSaved);
        var file = elsewhere.File("sized.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Assert.True(other.ChooseTextSize(size == TextSize.Larger ? TextSize.Largest : TextSize.Larger).IsSaved);
        var reading = other.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(other.Import(reading.Import!).IsSaved);
        Assert.Equal(size, other.Current.TextSize);
        Assert.Equal(size, SettingsStore.Open(otherPc.Path).Current.TextSize);

        Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 2, 0)));
    }

    [Fact]
    public void An_earlier_builds_files_without_a_text_size_read_as_the_standard_size()
    {
        var earlier = new JsonObject { ["version"] = "0.2.0", ["theme"] = "dark" };
        Assert.Equal(TextSize.Standard, SettingsExportFile.Decode(SettingsImportTests.Seal(earlier), SettingsStore.BuildVersion).TextSize);

        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseTextSize(TextSize.Largest).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var reading = settings.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        Assert.Equal(TextSize.Standard, settings.Current.TextSize);
        Assert.Equal(ThemeChoice.Dark, settings.Current.Theme);

        File.WriteAllText(Path.Combine(data.Path, SettingsStore.FileName), earlier.ToJsonString());
        Assert.Equal(TextSize.Standard, SettingsStore.Open(data.Path).Current.TextSize);
    }

    [Theory]
    [InlineData("110")]
    [InlineData("0")]
    [InlineData("-100")]
    [InlineData("125.5")]
    [InlineData("1.25")]
    [InlineData("\"125\"")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("4294967396")]
    public void Any_other_text_size_is_a_file_this_build_cannot_read_and_changes_nothing(string value)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseTextSize(TextSize.Larger).IsSaved);
        var path = Path.Combine(data.Path, SettingsStore.FileName);
        var damaged = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        damaged["textSize"] = JsonNode.Parse(value);
        File.WriteAllText(path, damaged.ToJsonString());
        var before = File.ReadAllBytes(path);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
        Assert.Equal(before, File.ReadAllBytes(path));

        var file = elsewhere.File("damaged.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(damaged));
        var reading = settings.ReadImport(file);
        Assert.NotNull(reading.Refusal);
        Assert.Equal(TextSize.Larger, settings.Current.TextSize);
    }

    [Fact]
    public void A_size_that_is_not_offered_is_refused_and_saves_nothing()
    {
        var settings = SettingsStore.Open(data.Path);
        var result = settings.ChooseTextSize((TextSize)110);

        Assert.False(result.IsSaved);
        Assert.False(File.Exists(Path.Combine(data.Path, SettingsStore.FileName)));
        Assert.Equal(TextSize.Standard, settings.Current.TextSize);
    }
}
