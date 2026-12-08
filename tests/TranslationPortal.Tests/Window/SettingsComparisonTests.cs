using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>What an import shows it will replace (G31): every part of the saved document that differs is said, and nothing when nothing differs.</summary>
public sealed class SettingsComparisonTests
{
    [Fact]
    public void Each_saved_part_that_differs_is_said_on_its_own_line()
    {
        using var data = new ScratchFolder();
        var changed = SettingsExportTests.ChangeEveryField(SettingsStore.Open(data.Path));
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        Assert.Empty(SettingsComparison.Differences(defaults, defaults with { }, Say));

        // A field added later is compared, or this fails: each property alone differing gives a line naming it.
        foreach (var property in typeof(SettingsDocument).GetProperties().Where(property => property.CanWrite && property.Name != nameof(SettingsDocument.Version)))
        {
            // A selection is compared between documents that both hold the profile it names, as an importable one does.
            var saved = property.Name is nameof(SettingsDocument.SelectedProfileId) or nameof(SettingsDocument.IncomingProfileId)
                ? defaults with { Profiles = changed.Profiles }
                : defaults;
            var file = saved with { };
            property.SetValue(file, property.GetValue(changed));
            var lines = SettingsComparison.Differences(saved, file, Say);
            Assert.True(lines.Count > 0, $"{property.Name} differs and nothing says so.");
            Assert.DoesNotContain(lines, line => line.StartsWith("Other saved details", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_preview_uses_the_names_shown_in_settings()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion) with { RecentConversationLength = 8 };
        var alternate = Hotkey.FromVirtualKey(0x79, HotkeyModifiers.None);
        var file = saved with
        {
            Hotkeys = saved.Hotkeys.SetItem(HotkeyAction.PassThrough, alternate),
            OutgoingOriginalVolume = 0.25,
            MonitorVolume = 0.5,
            RecentConversationLength = 4,
        };

        Assert.Equal(
            ["Translate on/off hotkey: F9 → F10", "Your mic in the call: 0 % → 25 %",
             "Hear the translation: 0 % → 50 %", "Conversation memory length: 8 → 4"],
            SettingsComparison.Differences(saved, file, key => key == alternate ? "F10" : "F9"));
    }

    [Fact]
    public void Profiles_only_reordered_are_still_said_to_differ()
    {
        using var data = new ScratchFolder();
        var settings = SettingsStore.Open(data.Path);
        var changed = SettingsExportTests.ChangeEveryField(settings);
        var reordered = changed with { Profiles = [.. changed.Profiles.Reverse()] };

        Assert.Equal([ProfileOrder], SettingsComparison.Differences(changed, reordered, Say));
        Assert.Equal([ProfileOrder, "Theme: Light → Dark"], SettingsComparison.Differences(
            changed with { Theme = ThemeChoice.Light }, reordered with { Theme = ThemeChoice.Dark }, Say));
    }

    [Fact]
    public void A_hotkey_said_in_the_same_words_as_another_is_still_said_to_differ()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var file = defaults with { Hotkeys = defaults.Hotkeys.SetItem(HotkeyAction.PushToTalk, Hotkey.FromVirtualKey(0x77, HotkeyModifiers.None)) };

        var lines = SettingsComparison.Differences(defaults, file, _ => "F8");

        Assert.Equal(["Push-to-talk hotkey: F8 → another key also shown as F8"], lines);
    }

    [Fact]
    public void An_import_says_a_media_key_by_its_name_as_the_hotkey_rows_do()
    {
        using var hotkeys = new HotkeysRig();
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var file = defaults with { Hotkeys = defaults.Hotkeys.SetItem(HotkeyAction.Incoming, Hotkey.FromScanCode(0x30, true, HotkeyModifiers.Ctrl)) };

        var lines = SettingsComparison.Differences(defaults, file, hotkeys.Hotkeys.Say);

        Assert.Equal(["Incoming hotkey: Not assigned → Strg + Volume Up"], lines);
    }

    [Fact]
    public void A_deleted_profile_is_said_with_its_languages_so_one_of_two_alike_named_can_be_told()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with
        {
            Profiles = [new("a", "Work", Language.Japanese, Language.English, ""), new("b", "Work", Language.MandarinChinese, Language.English, "")],
            SelectedProfileId = "a",
        };

        var lines = SettingsComparison.Differences(saved, saved with { Profiles = [saved.Profiles[0]] }, Say);

        Assert.Equal(["Profile “Work” is deleted (Mandarin Chinese → English)."], lines);
    }

    [Fact]
    public void A_volume_above_nothing_is_never_said_as_nothing()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion) with { OutgoingOriginalVolume = 0.00012 };

        var line = Assert.Single(SettingsComparison.Differences(defaults, defaults with { OutgoingOriginalVolume = 0.00004 }, Say));

        Assert.StartsWith("Your mic in the call: 0.01", line, StringComparison.Ordinal);
        Assert.Contains("→ 0.004", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_selection_moving_between_two_profiles_of_one_name_is_said()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with
        {
            Profiles = [new("a", "Game", Language.Japanese, Language.English, ""), new("b", "Game", Language.MandarinChinese, Language.English, "")],
            SelectedProfileId = "a",
        };

        var lines = SettingsComparison.Differences(saved, saved with { SelectedProfileId = "b" }, Say);

        Assert.Equal(["Selected profile: Game (Japanese → English) → Game (Mandarin Chinese → English)"], lines);
    }

    [Fact]
    public void A_volume_finer_than_the_views_show_and_another_device_of_the_same_name_are_said()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion) with { Microphone = new("mic-1", "Headset Microphone") };

        var lines = SettingsComparison.Differences(
            defaults, defaults with { OutgoingOriginalVolume = 0.00004, Microphone = new("mic-2", "Headset Microphone") }, Say);

        Assert.Contains("Microphone: Headset Microphone → another device named Headset Microphone", lines);
        Assert.Contains(lines, line => line.StartsWith("Your mic in the call: 0 % → 0.004", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_call_apps_sharing_a_display_name_at_different_paths_still_show_as_differing()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with { CallApp = new CallAppChoice(@"C:\Users\alice\AppData\Local\Discord\app-1\Discord.exe", "Discord", "Discord Inc.") };
        var moved = defaults with { CallApp = new CallAppChoice(@"C:\Users\alice\AppData\Local\Discord\app-2\Discord.exe", "Discord", "Discord Inc.") };
        var differentMeta = defaults with { CallApp = new CallAppChoice(@"C:\Users\alice\AppData\Local\Discord\app-1\Discord.exe", "Discord", "Other Co.") };

        var pathDiff = Assert.Single(SettingsComparison.Differences(saved, moved, Say));
        Assert.Contains(@"app-1\Discord.exe", pathDiff, StringComparison.Ordinal);
        Assert.Contains(@"app-2\Discord.exe", pathDiff, StringComparison.Ordinal);

        var metaDiff = Assert.Single(SettingsComparison.Differences(saved, differentMeta, Say));
        Assert.Contains("Discord Inc.", metaDiff, StringComparison.Ordinal);
        Assert.Contains("Other Co.", metaDiff, StringComparison.Ordinal);
    }

    [Fact]
    public void Incoming_profile_and_incoming_hotkey_differences_are_worded_clearly()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var p1 = new Profile("p1", "Apex", Language.Japanese, Language.English, "");
        var p2 = new Profile("p2", "Apex", Language.MandarinChinese, Language.English, "");
        var saved = defaults with { Profiles = [p1, p2], SelectedProfileId = "p1" };
        var file = saved with
        {
            IncomingProfileId = "p2",
            Hotkeys = saved.Hotkeys.SetItem(HotkeyAction.Incoming, Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None)),
        };

        var lines = SettingsComparison.Differences(saved, file, Say);

        Assert.Contains("Incoming profile: Same as outgoing → Apex (Mandarin Chinese → English)", lines);
        Assert.Contains("Incoming hotkey: Not assigned → key 68/0/None", lines);
    }

    [Fact]
    public void A_file_holding_one_profile_in_both_selections_is_said_to_end_a_separate_incoming_profile()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var apex = new Profile("p1", "Apex", Language.Japanese, Language.English, "");
        var banter = new Profile("p2", "Banter", Language.MandarinChinese, Language.English, "");
        var saved = defaults with { Profiles = [apex, banter], SelectedProfileId = "p1", IncomingProfileId = "p2" };

        var lines = SettingsComparison.Differences(saved, saved with { SelectedProfileId = "p2" }, Say);

        Assert.Equal(
            ["Selected profile: Apex (Japanese → English) → Banter (Mandarin Chinese → English)",
             "Incoming profile: Banter (Mandarin Chinese → English) → Same as outgoing"],
            lines);
        Assert.DoesNotContain(
            SettingsComparison.Differences(saved with { IncomingProfileId = null }, saved with { IncomingProfileId = "p1" }, Say),
            line => line.StartsWith("Incoming profile", StringComparison.Ordinal));
    }

    private const string ProfileOrder = "The order of the profiles changes.";

    private static string Say(Hotkey hotkey) => $"key {hotkey.ScanCode}/{hotkey.VirtualKey}/{hotkey.Modifiers}";
}
