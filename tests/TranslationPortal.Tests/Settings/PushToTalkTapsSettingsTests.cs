using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// Whether two short taps of push-to-talk cancel (G12) is a saved setting, on until the user turns it off: it is in
/// effect at the next start (G23), carried by an export, and read as on from a file written before it existed (G31).
/// </summary>
public sealed class PushToTalkTapsSettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void At_first_the_taps_cancel()
    {
        Assert.True(SettingsStore.Open(data.Path).Current.PushToTalkTapsCancel);
    }

    [Fact]
    public void Turned_off_it_is_saved_read_back_at_the_next_start_and_carried_by_an_export()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetPushToTalkTapsCancel(false).IsSaved);

        var saved = JsonNode.Parse(File.ReadAllText(data.File(SettingsStore.FileName)))!;
        Assert.False(saved["pushToTalkTapsCancel"]!.GetValue<bool>());
        Assert.False(SettingsStore.Open(data.Path).Current.PushToTalkTapsCancel);

        var file = elsewhere.File("taps.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        Assert.False(target.Current.PushToTalkTapsCancel);
    }

    [Fact]
    public void A_settings_json_and_an_export_written_before_the_setting_read_it_as_on()
    {
        var earlier = new JsonObject { ["version"] = "0.5.0", ["cueVolume"] = 0.7 };
        File.WriteAllText(data.File(SettingsStore.FileName), earlier.ToJsonString());

        var opened = SettingsStore.Open(data.Path).Current;
        Assert.True(opened.PushToTalkTapsCancel);
        Assert.Equal(0.7, opened.CueVolume);

        using var otherPc = new ScratchFolder();
        var target = SettingsStore.Open(otherPc.Path);
        Assert.True(target.SetPushToTalkTapsCancel(false).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        Assert.True(target.Current.PushToTalkTapsCancel);
    }

    [Fact]
    public void A_value_that_is_not_true_or_false_is_refused_and_changes_nothing()
    {
        var text = "{\"version\": \"0.5.0\", \"pushToTalkTapsCancel\": \"yes\"}";
        File.WriteAllText(data.File(SettingsStore.FileName), text);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
        Assert.Equal(text, File.ReadAllText(data.File(SettingsStore.FileName)));
    }
}
