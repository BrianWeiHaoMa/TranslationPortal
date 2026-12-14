using System.Text;
using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// Windows' default as the saved microphone or headphones (G23, G31, the presence entry): stored with no device name or
/// identifier, read back as itself, absent in an earlier build's file, refused where one slot holds a device and the
/// default at once; files of this build are refused by the build before it; and both devices chosen in one change.
/// </summary>
public sealed class WindowsDefaultDeviceSettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void Windows_default_devices_survive_a_restart_and_an_export_and_store_no_name_or_identifier()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        Assert.True(settings.ChooseHeadphones(DeviceChoice.WindowsDefault).IsSaved);

        var reopened = SettingsStore.Open(data.Path).Current;
        Assert.Equal(DeviceChoice.WindowsDefault, reopened.Microphone);
        Assert.Equal(DeviceChoice.WindowsDefault, reopened.Headphones);

        var saved = JsonNode.Parse(File.ReadAllBytes(Path.Combine(data.Path, "settings.json")))!;
        Assert.Null(saved["microphone"]);
        Assert.Null(saved["headphones"]);
        Assert.True((bool)saved["microphoneWindowsDefault"]!);
        Assert.True((bool)saved["headphonesWindowsDefault"]!);

        var file = elsewhere.File("defaults.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        var text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
        Assert.DoesNotContain("\"id\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"name\": \"\"", text, StringComparison.Ordinal);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        var reading = other.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(other.Import(reading.Import!).IsSaved);
        Assert.Equal(DeviceChoice.WindowsDefault, other.Current.Microphone);
        Assert.Equal(DeviceChoice.WindowsDefault, other.Current.Headphones);
    }

    [Fact]
    public void This_builds_export_is_refused_by_the_build_before_it_and_that_builds_file_imports_unchanged()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        var file = elsewhere.File("new.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        Assert.Equal(new Version(0, 10, 0), SettingsStore.BuildVersion);
        Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 2, 0)));

        var earlier = new JsonObject
        {
            ["version"] = "0.2.0",
            ["microphone"] = new JsonObject { ["id"] = "{0.0.1.00000000}.{4b1c}", ["name"] = "Microphone (USB Audio)" },
            ["headphones"] = null,
        };
        var read = SettingsExportFile.Decode(SettingsImportTests.Seal(earlier), SettingsStore.BuildVersion);
        Assert.Equal(new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)"), read.Microphone);
        Assert.False(read.Microphone!.FollowsWindowsDefault);
        Assert.Null(read.Headphones);

        File.WriteAllText(Path.Combine(data.Path, "settings.json"), earlier.ToJsonString());
        Assert.Equal(new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)"), SettingsStore.Open(data.Path).Current.Microphone);
    }

    [Theory]
    [InlineData("microphone")]
    [InlineData("headphones")]
    public void A_slot_naming_a_device_and_Windows_default_at_once_is_refused(string slot)
    {
        var contradictory = new JsonObject
        {
            ["version"] = "0.3.0",
            [slot] = new JsonObject { ["id"] = "{0.0.1.00000000}.{4b1c}", ["name"] = "Microphone (USB Audio)" },
            [slot + "WindowsDefault"] = true,
        };

        Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(SettingsImportTests.Seal(contradictory), SettingsStore.BuildVersion));
    }

    [Fact]
    public void A_fresh_document_chooses_no_device_and_Windows_default_is_chosen_only_when_asked()
    {
        var settings = SettingsStore.Open(data.Path);

        Assert.Null(settings.Current.Microphone);
        Assert.Null(settings.Current.Headphones);
    }

    [Fact]
    public void Use_Windows_defaults_chooses_both_in_one_save_only_while_neither_is_chosen_and_both_can_serve()
    {
        var settings = SettingsStore.Open(data.Path);
        var handed = new List<SettingsDocument>();
        using var _ = settings.Subscribe(handed.Add);
        handed.Clear();

        var refusedIneligible = settings.UseWindowsDefaults(() => false);
        Assert.Equal(SettingsOutcome.Refused, refusedIneligible.Outcome);
        Assert.Empty(handed);

        var saved = settings.UseWindowsDefaults(() => true);
        Assert.True(saved.IsSaved, saved.Reason);
        var document = Assert.Single(handed);
        Assert.Equal(DeviceChoice.WindowsDefault, document.Microphone);
        Assert.Equal(DeviceChoice.WindowsDefault, document.Headphones);

        using var otherFolder = new ScratchFolder();
        var other = SettingsStore.Open(otherFolder.Path);
        var mine = new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)");
        Assert.True(other.ChooseMicrophone(mine).IsSaved);
        var asked = false;
        var stale = other.UseWindowsDefaults(() => asked = true);
        Assert.Equal(SettingsOutcome.Refused, stale.Outcome);
        Assert.Equal(mine, other.Current.Microphone);
        Assert.Null(other.Current.Headphones);
        Assert.False(asked);
    }

    [Fact]
    public void Use_Windows_defaults_that_cannot_be_written_changes_nothing()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        var before = File.ReadAllBytes(Path.Combine(data.Path, "settings.json"));

        using (data.DenyCreatingFiles())
        {
            Assert.Equal(SettingsOutcome.NotSaved, settings.UseWindowsDefaults(() => true).Outcome);
        }

        Assert.Null(settings.Current.Microphone);
        Assert.Null(settings.Current.Headphones);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(data.Path, "settings.json")));
    }
}
