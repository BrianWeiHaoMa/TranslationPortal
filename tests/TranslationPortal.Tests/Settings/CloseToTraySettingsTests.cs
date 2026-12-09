using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// Keep running when I close the window as a saved setting of this build, 0.4.0 (G23, G31): saved in settings.json and in
/// exports, off in every earlier file, and an export holding it refused by the build before.
/// </summary>
public sealed class CloseToTraySettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void This_builds_export_holding_the_setting_is_refused_by_a_0_3_0_reader_and_imports_here()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetCloseToTray(true).IsSaved);
        var file = elsewhere.File("keep-running.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        Assert.Equal(new Version(0, 4, 0), SettingsStore.BuildVersion);
        Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 3, 0)));

        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        Assert.True(target.Current.CloseToTray);
    }

    [Fact]
    public void A_0_3_0_settings_json_and_export_without_the_setting_read_it_off_and_are_accepted()
    {
        var earlier = new JsonObject { ["version"] = "0.3.0", ["textSize"] = 125, ["listening"] = true };
        File.WriteAllText(data.File(SettingsStore.FileName), earlier.ToJsonString());

        var opened = SettingsStore.Open(data.Path).Current;
        Assert.False(opened.CloseToTray);
        Assert.True(opened.Listening);

        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        Assert.True(target.SetCloseToTray(true).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        Assert.False(target.Current.CloseToTray);
        Assert.Equal(TextSize.Larger, target.Current.TextSize);
    }

    [Fact]
    public void The_setting_is_saved_whole_in_settings_json_and_read_back_at_the_next_start()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.False(settings.Current.CloseToTray);

        Assert.True(settings.SetCloseToTray(true).IsSaved);

        Assert.True(JsonNode.Parse(File.ReadAllText(data.File(SettingsStore.FileName)))!["closeToTray"]!.GetValue<bool>());
        Assert.True(SettingsStore.Open(data.Path).Current.CloseToTray);
        Assert.True(settings.SetCloseToTray(false).IsSaved);
        Assert.False(SettingsStore.Open(data.Path).Current.CloseToTray);
    }

    [Fact]
    public void A_save_that_cannot_be_written_leaves_the_setting_as_it_was()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetRecentConversationLength(3).IsSaved);
        var before = File.ReadAllBytes(data.File(SettingsStore.FileName));

        using (data.DenyCreatingFiles())
        {
            Assert.False(settings.SetCloseToTray(true).IsSaved);
        }

        Assert.False(settings.Current.CloseToTray);
        Assert.Equal(before, File.ReadAllBytes(data.File(SettingsStore.FileName)));
    }
}
