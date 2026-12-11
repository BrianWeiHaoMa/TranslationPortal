using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>No two hotkeys are the same, compared by key identity and the set of modifiers (G11, Composition Hotkeys).</summary>
public sealed class HotkeyTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void The_same_key_with_the_same_modifiers_in_another_order_is_refused_and_the_old_assignment_kept()
    {
        var settings = SettingsStore.Open(folder.Path);
        var passThrough = Hotkey.FromScanCode(0x21, false, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift);
        Assert.True(settings.AssignHotkey(HotkeyAction.PassThrough, passThrough).IsSaved);
        var cancel = Hotkey.FromScanCode(0x2E, false, HotkeyModifiers.None);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, cancel).IsSaved);

        var result = settings.AssignHotkey(HotkeyAction.Cancel, Hotkey.FromScanCode(0x21, false, HotkeyModifiers.Shift | HotkeyModifiers.Ctrl));

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.Equal(cancel, settings.Current.HotkeyFor(HotkeyAction.Cancel));
        Assert.Equal(cancel, SettingsStore.Open(folder.Path).Current.HotkeyFor(HotkeyAction.Cancel));
    }

    [Fact]
    public void Modifiers_saved_in_another_order_still_make_the_hotkey_equal()
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {"version": "0.1.0", "hotkeys": {"passThrough": {"scanCode": 33, "extended": false, "modifiers": ["shift", "ctrl"]}}}
            """);
        var settings = SettingsStore.Open(folder.Path);

        var result = settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromScanCode(33, false, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift));

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Off));
    }

    [Fact]
    public void Keys_differing_only_in_the_extended_key_flag_are_different()
    {
        var settings = SettingsStore.Open(folder.Path);
        // Left Ctrl and right Ctrl share scan code 0x1D; the right one carries the extended-key flag.
        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, Hotkey.FromScanCode(0x1D, false, HotkeyModifiers.None)).IsSaved);

        Assert.True(settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromScanCode(0x1D, true, HotkeyModifiers.None)).IsSaved);

        var reopened = SettingsStore.Open(folder.Path).Current;
        Assert.Equal(Hotkey.FromScanCode(0x1D, false, HotkeyModifiers.None), reopened.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(Hotkey.FromScanCode(0x1D, true, HotkeyModifiers.None), reopened.HotkeyFor(HotkeyAction.Off));
    }

    [Fact]
    public void The_same_key_with_other_modifiers_is_different()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, Hotkey.FromScanCode(0x21, false, HotkeyModifiers.Ctrl)).IsSaved);

        Assert.True(settings.AssignHotkey(HotkeyAction.PassThrough, Hotkey.FromScanCode(0x21, false, HotkeyModifiers.Ctrl | HotkeyModifiers.Alt)).IsSaved);
    }

    [Fact]
    public void A_key_with_no_scan_code_is_identified_by_its_virtual_key_code()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromVirtualKey(0xB3, HotkeyModifiers.None)).IsSaved);

        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Cancel, Hotkey.FromVirtualKey(0xB3, HotkeyModifiers.None)).Outcome);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, Hotkey.FromVirtualKey(0xB2, HotkeyModifiers.None)).IsSaved);
        Assert.Equal(Hotkey.FromVirtualKey(0xB3, HotkeyModifiers.None), SettingsStore.Open(folder.Path).Current.HotkeyFor(HotkeyAction.Off));
    }

    [Fact]
    public void A_hotkey_reassigned_to_the_key_it_already_has_is_accepted()
    {
        var settings = SettingsStore.Open(folder.Path);
        var pushToTalk = settings.Current.HotkeyFor(HotkeyAction.PushToTalk)!.Value;

        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, pushToTalk).IsSaved);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.PassThrough, pushToTalk).Outcome);
    }

    [Fact]
    public void Off_and_cancel_are_unassigned_until_assigned_and_then_survive_a_restart()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Off));
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Cancel));
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.Null(SettingsStore.Open(folder.Path).Current.HotkeyFor(HotkeyAction.Off));

        Assert.True(settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None)).IsSaved);

        var reopened = SettingsStore.Open(folder.Path).Current;
        Assert.Equal(Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None), reopened.HotkeyFor(HotkeyAction.Off));
        Assert.Null(reopened.HotkeyFor(HotkeyAction.Cancel));
    }

    [Fact]
    public void A_hotkey_naming_no_key_is_refused()
    {
        var settings = SettingsStore.Open(folder.Path);

        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Off, default).Outcome);

        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Off));
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void A_hotkey_outside_what_a_keyboard_reports_cannot_be_made()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Hotkey.FromScanCode(0, false, HotkeyModifiers.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hotkey.FromScanCode(0x100, false, HotkeyModifiers.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hotkey.FromVirtualKey(0, HotkeyModifiers.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hotkey.FromVirtualKey(0x21, (HotkeyModifiers)16));
    }

    [Theory]
    [InlineData(HotkeyAction.Off)]
    [InlineData(HotkeyAction.Cancel)]
    public void Off_and_cancel_return_to_unassigned_and_stay_so_after_a_restart(HotkeyAction action)
    {
        var settings = SettingsStore.Open(folder.Path);
        var key = Hotkey.FromScanCode(0x41, false, HotkeyModifiers.Alt);
        Assert.True(settings.AssignHotkey(action, key).IsSaved);

        Assert.True(settings.ClearHotkey(action).IsSaved);

        Assert.Null(settings.Current.HotkeyFor(action));
        Assert.Null(SettingsStore.Open(folder.Path).Current.HotkeyFor(action));
        // The cleared combination is free for another hotkey.
        Assert.True(settings.AssignHotkey(action == HotkeyAction.Off ? HotkeyAction.Cancel : HotkeyAction.Off, key).IsSaved);
    }

    [Theory]
    [InlineData(HotkeyAction.PushToTalk)]
    [InlineData(HotkeyAction.PassThrough)]
    public void Push_to_talk_and_pass_through_cannot_be_cleared_and_keep_their_key(HotkeyAction action)
    {
        var settings = SettingsStore.Open(folder.Path);
        var before = settings.Current.HotkeyFor(action);

        var result = settings.ClearHotkey(action);

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.NotNull(result.Reason);
        Assert.Equal(before, settings.Current.HotkeyFor(action));
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void A_mouse_button_is_stored_as_that_button_and_is_the_same_hotkey_after_a_new_start()
    {
        var settings = SettingsStore.Open(folder.Path);
        var mouse4 = Hotkey.FromButton(MouseButton.X1, HotkeyModifiers.None);
        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, mouse4).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, Hotkey.FromButton(MouseButton.Middle, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift)).IsSaved);

        var reopened = SettingsStore.Open(folder.Path);

        Assert.Equal(mouse4, reopened.Current.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(Hotkey.FromButton(MouseButton.Middle, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift), reopened.Current.HotkeyFor(HotkeyAction.Cancel));
        // A shape of its own, never a key's codes: Windows' virtual-key code for this button would make it a key.
        using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        var stored = saved.RootElement.GetProperty("hotkeys").GetProperty("pushToTalk");
        Assert.Equal("x1", stored.GetProperty("button").GetString());
        Assert.False(stored.TryGetProperty("scanCode", out _));
        Assert.False(stored.TryGetProperty("virtualKey", out _));
    }

    [Fact]
    public void A_button_another_hotkey_has_is_refused_while_the_key_beside_it_is_not()
    {
        var settings = SettingsStore.Open(folder.Path);
        var mouse4 = Hotkey.FromButton(MouseButton.X1, HotkeyModifiers.None);
        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, mouse4).IsSaved);

        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromButton(MouseButton.X1, HotkeyModifiers.None)).Outcome);
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, SettingsDocument.DefaultPushToTalk).IsSaved);
        // Windows gives Mouse 4 the virtual-key code 05; a key a keyboard reports by it is another hotkey.
        Assert.True(settings.AssignHotkey(HotkeyAction.Incoming, Hotkey.FromVirtualKey(0x05, HotkeyModifiers.None)).IsSaved);
        Assert.Equal(mouse4, SettingsStore.Open(folder.Path).Current.HotkeyFor(HotkeyAction.PushToTalk));
    }

    [Theory]
    [InlineData("""{"button": "left", "modifiers": []}""")]
    [InlineData("""{"button": "right", "modifiers": []}""")]
    [InlineData("""{"button": "x3", "modifiers": []}""")]
    [InlineData("""{"button": 2, "modifiers": []}""")]
    [InlineData("""{"button": "x1", "scanCode": 66, "extended": false, "modifiers": []}""")]
    [InlineData("""{"button": "middle", "virtualKey": 4, "modifiers": []}""")]
    public void A_settings_file_naming_another_button_or_a_key_and_a_button_is_unreadable_and_left_as_it_is(string hotkey)
    {
        var text = $$$"""{"version": "{{{SettingsStore.BuildVersion}}}", "hotkeys": {"pushToTalk": {{{hotkey}}}}}""";
        File.WriteAllText(folder.File(SettingsStore.FileName), text);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(folder.Path));
        Assert.Equal(text, File.ReadAllText(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void A_settings_file_of_the_shape_before_buttons_reads_as_before()
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {"version": "0.3.0", "hotkeys": {"pushToTalk": {"scanCode": 66, "extended": false, "modifiers": []}, "off": {"virtualKey": 179, "modifiers": ["ctrl"]}}}
            """);

        var current = SettingsStore.Open(folder.Path).Current;

        Assert.Equal(Hotkey.FromScanCode(66, false, HotkeyModifiers.None), current.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(Hotkey.FromVirtualKey(179, HotkeyModifiers.Ctrl), current.HotkeyFor(HotkeyAction.Off));
        Assert.Equal(SettingsDocument.DefaultPassThrough, current.HotkeyFor(HotkeyAction.PassThrough));
    }
}
