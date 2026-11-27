using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// A model file whose reading the check holds back, so a host's load of it stays unanswered for as long as the check
/// wants: a batch oplock on the file, which makes the next open of it by another handle wait inside Windows until the
/// check lets go. That open's arrival is seen as the oplock's break. Opens for attributes alone pass.
/// </summary>
internal sealed class HeldModelFile : IDisposable
{
    private const uint GenericRead = 0x80000000;
    private const uint ShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenExisting = 3;
    private const uint Overlapped = 0x40000000;
    private const uint RequestBatchOplock = 0x00090008;
    private const int IoPending = 997;
    private const int OplockNotGranted = 300;
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    private readonly ManualResetEvent broken = new(false);
    private readonly IntPtr overlapped;
    private SafeFileHandle? handle;
    private bool pending;

    /// <summary>Holds <paramref name="path"/>; until then something else may have it open, as a scanner can just after it is written.</summary>
    public HeldModelFile(string path)
    {
        overlapped = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        var error = 0;
        var granted = SpinWait.SpinUntil(() =>
        {
            handle?.Dispose();
            broken.Reset();
            Marshal.StructureToPtr(new NativeOverlapped { EventHandle = broken.SafeWaitHandle.DangerousGetHandle() }, overlapped, false);
            handle = CreateFileW(path, GenericRead, ShareAll, IntPtr.Zero, OpenExisting, Overlapped, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                throw new Win32Exception();
            }

            // Granted, the request stays pending until the oplock breaks.
            DeviceIoControl(handle, RequestBatchOplock, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, overlapped);
            error = Marshal.GetLastPInvokeError();
            return error == IoPending || error != OplockNotGranted;
        }, Generous);
        pending = granted && error == IoPending;
        if (!pending)
        {
            Dispose();
            throw new Win32Exception(error, $"No oplock on {path}.");
        }
    }

    /// <summary>Whether another handle has opened the file, and so waits on it, within <paramref name="within"/>.</summary>
    public bool Opened(TimeSpan within) => broken.WaitOne(within);

    /// <summary>Lets go: every open waiting on the file goes on.</summary>
    public void Dispose()
    {
        if (handle is { } held)
        {
            handle = null;
            held.Dispose();
        }

        // Closing ends a pending request, which signals the event; only then is its memory free.
        if (!pending || broken.WaitOne(Generous))
        {
            Marshal.FreeHGlobal(overlapped);
        }

        broken.Dispose();
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device, uint code, IntPtr input, uint inputSize, IntPtr output, uint outputSize, IntPtr returned, IntPtr overlapped);
}
