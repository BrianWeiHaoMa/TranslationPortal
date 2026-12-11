using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.RawMouseReports;

namespace TranslationPortal.Tests.Hotkeys.Edge;

/// <summary>
/// A Raw Input mouse report read as winuser.h lays it out (RAWINPUTHEADER, then RAWMOUSE, whose usButtonFlags hold a
/// change to down and a change to up for each button, several at once): every change of the middle and side buttons is
/// read, and nothing else the mouse reports (S3; G11 never the left or right button).
/// </summary>
public sealed class RawMouseReportTests
{
    [Theory]
    [InlineData(MiddleDown, MouseButton.Middle, true)]
    [InlineData(MiddleUp, MouseButton.Middle, false)]
    [InlineData(X1Down, MouseButton.X1, true)]
    [InlineData(X1Up, MouseButton.X1, false)]
    [InlineData(X2Down, MouseButton.X2, true)]
    [InlineData(X2Up, MouseButton.X2, false)]
    public void Each_middle_and_side_button_change_is_that_button_going_down_or_up(ushort flags, MouseButton button, bool isDown) =>
        Assert.Equal([KeyStroke.OfButton(button, isDown)], Read(Report(flags)));

    [Fact]
    public void One_report_with_a_side_button_going_down_and_the_other_going_up_yields_both_the_release_first()
    {
        Assert.Equal([KeyStroke.OfButton(MouseButton.X1, false), KeyStroke.OfButton(MouseButton.X2, true)], Read(Report(X2Down | X1Up)));
        Assert.Equal([KeyStroke.OfButton(MouseButton.X2, false), KeyStroke.OfButton(MouseButton.X1, true)], Read(Report(X1Down | X2Up)));
    }

    [Fact]
    public void Every_button_changing_in_one_report_is_read_in_a_fixed_order_and_a_click_within_one_report_ends_up()
    {
        Assert.Equal(
            [KeyStroke.OfButton(MouseButton.Middle, true), KeyStroke.OfButton(MouseButton.X1, true), KeyStroke.OfButton(MouseButton.X2, true)],
            Read(Report(X2Down | MiddleDown | X1Down | LeftDown)));
        Assert.Equal([KeyStroke.OfButton(MouseButton.Middle, true), KeyStroke.OfButton(MouseButton.Middle, false)], Read(Report(MiddleDown | MiddleUp)));
    }

    [Theory]
    [InlineData(LeftDown)]
    [InlineData(LeftUp)]
    [InlineData(RightDown)]
    [InlineData(RightUp)]
    [InlineData(LeftDown | RightUp)]
    public void The_left_and_right_buttons_are_read_as_nothing(ushort flags) => Assert.Empty(Read(Report(flags)));

    [Fact]
    public void Movement_and_the_wheels_are_read_as_nothing()
    {
        Assert.Empty(Read(Report(0, lastX: 12, lastY: -7)));
        Assert.Empty(Read(Report(Wheel, buttonData: 120)));
        Assert.Empty(Read(Report(HorizontalWheel, buttonData: unchecked((ushort)-120))));
    }

    [Fact]
    public void A_keyboard_s_report_or_one_too_short_is_read_as_nothing_and_a_mouse_s_is_no_key()
    {
        Assert.Empty(Read(Report(X1Down, type: 1)));
        Assert.Empty(Read(Report(X1Down).AsSpan(0, RawKeyboardReport.HeaderSize + 4).ToArray()));
        Assert.False(RawKeyboardReport.TryRead(Report(X1Down), out _));
    }

    [Fact]
    public void Movement_handed_to_the_stand_in_edge_reaches_nothing_beyond_it()
    {
        using var rig = new HotkeysRig();
        rig.Assign(HotkeyAction.Off, HotkeysRig.Button(MouseButton.Middle));

        for (var report = 0; report < 1000; report++)
        {
            rig.Edge.Mouse(0, lastX: 1, lastY: report % 3);
        }

        rig.Edge.Mouse(Wheel);
        Assert.Equal(0, rig.Edge.HandedOver);
        Assert.Empty(rig.Reports);
    }

    private static KeyStroke[] Read(byte[] report)
    {
        var changes = new KeyStroke[RawMouseReport.MostChanges];
        return changes[..RawMouseReport.Read(report, changes)];
    }
}
