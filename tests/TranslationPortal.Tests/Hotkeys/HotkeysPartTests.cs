using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeyReport;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// The assignments are those of the settings document current at the start and of each one saved after; a hotkey
/// reported pressed is released once, at the latest when its assignment changes; the shutdown ends everything
/// (Composition Hotkeys, G8, G26).
/// </summary>
public sealed class HotkeysPartTests : IDisposable
{
    private readonly HotkeysRig rig = new();

    public void Dispose() => rig.Dispose();

    [Fact]
    public void A_saved_reassignment_takes_effect()
    {
        rig.Assign(HotkeyAction.PushToTalk, HotkeysRig.Key(KeyboardKey.F7));

        rig.Down(KeyboardKey.F8);
        rig.Up(KeyboardKey.F8);
        var down = rig.Down(KeyboardKey.F7);
        var up = rig.Up(KeyboardKey.F7);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }

    [Fact]
    public void The_assignments_saved_before_the_start_are_the_ones_in_effect()
    {
        using var folder = new ScratchFolder();
        var saved = SettingsStore.Open(folder.Path);
        Assert.True(saved.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Alt)).IsSaved);
        var settings = SettingsStore.Open(folder.Path);
        var edge = new StandInKeyboardEdge();
        var reports = new List<HotkeyReport>();
        var hotkeys = TranslationPortal.Hotkeys.HotkeysPart.Start(edge, new StandInClock(), settings, (action, motion, at) => reports.Add(new(action, motion, at)));

        edge.Down(KeyboardKey.LeftAlt);
        edge.Down(KeyboardKey.F7);
        hotkeys.Shutdown();

        Assert.Equal([KeyMotion.Press, KeyMotion.Release], reports.Select(report => report.Motion));
        Assert.All(reports, report => Assert.Equal(HotkeyAction.Off, report.Hotkey));
    }

    [Fact]
    public void A_held_hotkey_is_released_when_its_assignment_changes_and_its_key_after_reports_nothing()
    {
        var down = rig.Down(KeyboardKey.F8);
        var changedAt = rig.Tick();

        rig.Assign(HotkeyAction.PushToTalk, HotkeysRig.Key(KeyboardKey.F7));
        rig.Edge.Down(KeyboardKey.F8);
        rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, changedAt)], rig.Reports);
    }

    [Fact]
    public void A_held_hotkey_is_released_when_it_is_unassigned_by_another_taking_its_key()
    {
        var down = rig.Down(KeyboardKey.F8);
        var changedAt = rig.Tick();

        Assert.True(rig.Settings.AssignHotkey(HotkeyAction.PushToTalk, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F8));
        rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, changedAt)], rig.Reports);
    }

    [Fact]
    public void A_held_hotkey_stays_held_across_a_save_that_leaves_it_assigned()
    {
        var down = rig.Down(KeyboardKey.F8);

        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F7));
        var up = rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }

    [Fact]
    public void A_key_newly_assigned_while_it_is_down_acts_only_once_pressed_again()
    {
        rig.Down(KeyboardKey.F7);
        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F7));
        rig.Down(KeyboardKey.LeftShift);
        rig.Up(KeyboardKey.F7);
        var down = rig.Down(KeyboardKey.F7);

        Assert.Equal([Press(HotkeyAction.Cancel, down)], rig.Reports);
    }

    [Fact]
    public void A_save_naming_another_key_leaves_a_key_down_able_to_become_held()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.F7);
        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.Enter));
        var ctrl = rig.Down(KeyboardKey.LeftCtrl);

        Assert.Equal([Press(HotkeyAction.Off, ctrl)], rig.Reports);
    }

    [Fact]
    public void A_hotkey_held_at_shutdown_is_released_then_and_nothing_follows()
    {
        var down = rig.Down(KeyboardKey.F8);
        var shutdownAt = rig.Tick();

        rig.Hotkeys.Shutdown();
        rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, shutdownAt)], rig.Reports);
    }

    [Fact]
    public void After_shutdown_nothing_is_reported_and_the_edge_is_released()
    {
        rig.Down(KeyboardKey.F8);
        var heard = rig.Reports.Count;
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);
        rig.Down(KeyboardKey.F9);
        var pending = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Hotkeys.Shutdown();
        rig.Assign(HotkeyAction.PushToTalk, HotkeysRig.Key(KeyboardKey.F7));
        rig.Edge.Up(KeyboardKey.F8);
        rig.Hotkeys.Shutdown();

        Assert.True(rig.Edge.Disposed);
        Assert.True(asked.TryPeek(out _));
        Assert.True(pending.Completion.IsCompleted);
        Assert.True(rig.Hotkeys.AskForCombinations(CancellationToken.None).Completion.IsCompleted);
        Assert.Equal(heard + 1, rig.Reports.Count);
    }

    [Fact]
    public async Task Strokes_and_saves_from_two_threads_leave_every_press_released_once()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F9, HotkeyModifiers.Ctrl));
        using var go = new Barrier(2);
        var saves = Task.Run(() =>
        {
            go.SignalAndWait();
            for (var round = 0; round < 50; round++)
            {
                var key = round % 2 == 0 ? KeyboardKey.F7 : KeyboardKey.F8;
                Assert.True(rig.Settings.AssignHotkey(HotkeyAction.PushToTalk, HotkeysRig.Key(key)).IsSaved);
            }
        });
        go.SignalAndWait();
        for (var round = 0; round < 500; round++)
        {
            rig.Edge.Down(KeyboardKey.F7);
            rig.Edge.Down(KeyboardKey.F8);
            rig.Edge.Up(KeyboardKey.F7);
            rig.Edge.Up(KeyboardKey.F8);
        }

        await saves;
        var open = new HashSet<HotkeyAction>();
        foreach (var report in rig.Reports)
        {
            Assert.True(report.Motion == KeyMotion.Press ? open.Add(report.Hotkey) : open.Remove(report.Hotkey), $"{report} out of turn");
        }

        Assert.Empty(open);
    }
}
