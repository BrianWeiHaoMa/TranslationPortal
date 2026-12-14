using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// The clear-memory hotkey as saved (G11, G23, G31): unassigned until the user assigns it, never the same as another,
/// clearable, kept across a restart and carried by an export; absent from an earlier build's file, where it reads as
/// unassigned. The build that adds it is refused by the build before it.
/// </summary>
public sealed class ClearConversationHotkeySettingsTests : IDisposable
{
    private static readonly Hotkey F10 = Hotkey.FromScanCode(0x44, false, HotkeyModifiers.Ctrl);

    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void It_is_unassigned_until_assigned_and_then_survives_a_restart()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.ClearConversation));
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.Null(SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.ClearConversation));

        Assert.True(settings.AssignHotkey(HotkeyAction.ClearConversation, F10).IsSaved);

        Assert.Equal(F10, SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.ClearConversation));
        var saved = JsonNode.Parse(File.ReadAllBytes(data.File(SettingsStore.FileName)))!;
        Assert.NotNull(saved["hotkeys"]!["clearConversation"]);
    }

    [Fact]
    public void It_is_never_the_same_as_another_hotkey_either_way()
    {
        var settings = SettingsStore.Open(data.Path);
        var pushToTalk = settings.Current.HotkeyFor(HotkeyAction.PushToTalk)!.Value;

        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.ClearConversation, pushToTalk).Outcome);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.ClearConversation));

        Assert.True(settings.AssignHotkey(HotkeyAction.ClearConversation, F10).IsSaved);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Cancel, F10).Outcome);
        Assert.Null(SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.Cancel));
    }

    [Fact]
    public void It_returns_to_unassigned_and_its_key_is_free_again()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(SettingsStore.CanClearHotkey(HotkeyAction.ClearConversation));
        Assert.True(settings.AssignHotkey(HotkeyAction.ClearConversation, F10).IsSaved);

        Assert.True(settings.ClearHotkey(HotkeyAction.ClearConversation).IsSaved);

        Assert.Null(SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.ClearConversation));
        Assert.True(settings.AssignHotkey(HotkeyAction.Incoming, F10).IsSaved);
    }

    [Fact]
    public void An_export_carries_it_and_an_import_replaces_it_both_ways()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.AssignHotkey(HotkeyAction.ClearConversation, F10).IsSaved);
        var assigned = elsewhere.File("assigned.tpsettings");
        Assert.True(settings.Export(assigned).IsSaved);
        Assert.True(settings.ClearHotkey(HotkeyAction.ClearConversation).IsSaved);
        var unassigned = elsewhere.File("unassigned.tpsettings");
        Assert.True(settings.Export(unassigned).IsSaved);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Import(other, assigned);
        Assert.Equal(F10, SettingsStore.Open(otherPc.Path).Current.HotkeyFor(HotkeyAction.ClearConversation));
        Import(other, unassigned);
        Assert.Null(SettingsStore.Open(otherPc.Path).Current.HotkeyFor(HotkeyAction.ClearConversation));

        var refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(assigned), new Version(0, 8, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.8.0")]
    [InlineData("0.5.0")]
    public void An_earlier_builds_files_read_it_as_unassigned(string version)
    {
        var earlier = new JsonObject
        {
            ["version"] = version,
            ["hotkeys"] = new JsonObject { ["off"] = new JsonObject { ["scanCode"] = 0x20, ["extended"] = false, ["modifiers"] = new JsonArray("alt") } },
        };
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.AssignHotkey(HotkeyAction.ClearConversation, F10).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));

        Import(settings, file);

        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.ClearConversation));
        Assert.Equal(Hotkey.FromScanCode(0x20, false, HotkeyModifiers.Alt), settings.Current.HotkeyFor(HotkeyAction.Off));
        File.WriteAllText(data.File(SettingsStore.FileName), earlier.ToJsonString());
        Assert.Null(SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.ClearConversation));
    }

    private static void Import(SettingsStore store, string file)
    {
        var reading = store.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(store.Import(reading.Import!).IsSaved);
    }
}
