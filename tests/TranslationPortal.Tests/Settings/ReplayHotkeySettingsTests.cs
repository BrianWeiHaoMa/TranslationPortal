using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// The replay hotkey as saved (G11, G23, G31): unassigned until the user assigns it, never the same as another,
/// clearable, kept across a restart, and carried by an export beside both voice speeds and the clear-memory hotkey;
/// an earlier build's file reads it as unassigned, and the build before it refuses this build's export.
/// </summary>
public sealed class ReplayHotkeySettingsTests : IDisposable
{
    private static readonly Hotkey F9 = Hotkey.FromScanCode(0x43, false, HotkeyModifiers.Ctrl);
    private static readonly Hotkey F10 = Hotkey.FromScanCode(0x44, false, HotkeyModifiers.Ctrl);

    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void It_is_unassigned_until_assigned_survives_a_restart_and_returns_to_unassigned()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Replay));
        var pushToTalk = settings.Current.HotkeyFor(HotkeyAction.PushToTalk)!.Value;
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Replay, pushToTalk).Outcome);

        Assert.True(settings.AssignHotkey(HotkeyAction.Replay, F9).IsSaved);

        Assert.Equal(F9, SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.Replay));
        Assert.NotNull(JsonNode.Parse(File.ReadAllBytes(data.File(SettingsStore.FileName)))!["hotkeys"]!["replay"]);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.ClearConversation, F9).Outcome);
        Assert.True(SettingsStore.CanClearHotkey(HotkeyAction.Replay));
        Assert.True(settings.ClearHotkey(HotkeyAction.Replay).IsSaved);
        Assert.Null(SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.Replay));
        Assert.Equal(("replay", "Replay"), (HotkeyMessages.Name(HotkeyAction.Replay), HotkeyMessages.Capitalized(HotkeyAction.Replay)));
    }

    [Fact]
    public void An_export_carries_both_speeds_and_both_new_hotkeys_and_the_build_before_refuses_it()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.AssignHotkey(HotkeyAction.Replay, F9).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.ClearConversation, F10).IsSaved);
        Assert.True(settings.SetOutgoingVoiceSpeed(VoiceSpeed.Faster).IsSaved);
        Assert.True(settings.SetIncomingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        var file = elsewhere.File("all.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        var reading = other.ReadImport(file);
        Assert.Null(reading.Refusal);
        var rows = SettingsComparison.Differences(other.Current, reading.Import!.Document, hotkey => hotkey.ToString());
        Assert.Contains(rows, row => row.Label == "Replay hotkey" && row.Before == "Not assigned");
        Assert.True(other.Import(reading.Import!).IsSaved);

        var imported = SettingsStore.Open(otherPc.Path).Current;
        Assert.Equal(
            (F9, F10, VoiceSpeed.Faster, VoiceSpeed.Slowest),
            (imported.HotkeyFor(HotkeyAction.Replay), imported.HotkeyFor(HotkeyAction.ClearConversation), imported.OutgoingVoiceSpeed, imported.IncomingVoiceSpeed));
        Assert.Equal(new Version(0, 11, 0), SettingsStore.BuildVersion);
        var refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 9, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_from_the_build_before_reads_it_as_unassigned()
    {
        var earlier = new JsonObject
        {
            ["version"] = "0.9.0",
            ["hotkeys"] = new JsonObject { ["clearConversation"] = new JsonObject { ["scanCode"] = 0x44, ["extended"] = false, ["modifiers"] = new JsonArray("ctrl") } },
        };
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.AssignHotkey(HotkeyAction.Replay, F9).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));

        var reading = settings.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);

        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Replay));
        Assert.Equal(F10, settings.Current.HotkeyFor(HotkeyAction.ClearConversation));
    }
}
