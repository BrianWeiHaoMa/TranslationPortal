using System.Buffers.Binary;
using TranslationPortal.Hotkeys.Edge;

namespace TranslationPortal.Tests.Hotkeys.Edge;

/// <summary>
/// A Raw Input keyboard report read as Windows lays it out (RAWINPUTHEADER, then RAWKEYBOARD): the make code with its
/// E0 prefix as the extended-key flag, the break flag as up, and the reports that name no key dropped (S3).
/// </summary>
public sealed class RawKeyboardReportTests
{
    private const ushort Break = 0x01;
    private const ushort E0 = 0x02;
    private const ushort E1 = 0x04;

    [Fact]
    public void A_make_is_a_key_going_down_with_its_scan_code()
    {
        Assert.True(RawKeyboardReport.TryRead(Report(0x42, 0, 0x77), out var stroke));

        Assert.Equal(new KeyStroke(0x42, false, 0x77, true), stroke);
    }

    [Fact]
    public void The_E0_prefix_is_the_extended_key_flag_and_a_break_is_up()
    {
        Assert.True(RawKeyboardReport.TryRead(Report(0x1C, E0 | Break, 0x0D), out var stroke));

        Assert.Equal(new KeyStroke(0x1C, true, 0x0D, false), stroke);
    }

    [Fact]
    public void A_report_with_no_scan_code_is_identified_by_its_virtual_key()
    {
        Assert.True(RawKeyboardReport.TryRead(Report(0, 0, 0xA6), out var stroke));

        Assert.Equal(new KeyStroke(0, false, 0xA6, true), stroke);
    }

    [Fact]
    public void Pause_with_its_E1_prefix_is_identified_by_its_virtual_key_and_never_as_ctrl()
    {
        Assert.True(RawKeyboardReport.TryRead(Report(0x1D, E1, 0x13), out var stroke));

        Assert.Equal(new KeyStroke(0, false, 0x13, true), stroke);
    }

    [Theory]
    [InlineData(0x2A, E0, 0xFF)] // the shift Windows adds around some keys, which names no key pressed
    [InlineData(0xFF, 0, 0xFF)] // the keyboard's overrun
    [InlineData(0x45, 0, 0xFF)]
    public void A_report_naming_no_key_is_dropped(int makeCode, ushort flags, int virtualKey) =>
        Assert.False(RawKeyboardReport.TryRead(Report((ushort)makeCode, flags, (ushort)virtualKey), out _));

    [Fact]
    public void A_report_from_another_kind_of_device_is_dropped()
    {
        var mouse = Report(0x42, 0, 0x77);
        BinaryPrimitives.WriteUInt32LittleEndian(mouse, 0);

        Assert.False(RawKeyboardReport.TryRead(mouse, out _));
        Assert.False(RawKeyboardReport.TryRead(mouse.AsSpan(0, 20), out _));
    }

    /// <summary>RAWINPUT for a keyboard: the header (type, size, device handle, wParam), then RAWKEYBOARD.</summary>
    private static byte[] Report(ushort makeCode, ushort flags, ushort virtualKey)
    {
        var header = 8 + (2 * IntPtr.Size);
        var bytes = new byte[header + 16];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header), makeCode);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header + 2), flags);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header + 6), virtualKey);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(header + 8), (flags & Break) != 0 ? 0x101u : 0x100u);
        return bytes;
    }
}
