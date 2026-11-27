using System.Runtime.InteropServices;

namespace TranslationPortal.Window;

/// <summary>
/// Windows' app colour mode read through <c>Windows.UI.ViewManagement.UISettings</c>, as S8 names it:
/// <c>GetColorValue(UIColorType.Foreground)</c> is light while apps are asked to be dark, and <c>ColorValuesChanged</c>
/// fires when the user changes the mode. The projects reference no Windows SDK projection, so the class is activated
/// through <c>RoActivateInstance</c> and called through its own declarations, taken from the Windows SDK 10.0.22621
/// header <c>windows.ui.viewmanagement.h</c>.
/// </summary>
internal sealed class WindowsAppColourMode : IAppColourMode, IDisposable
{
    private const string ClassName = "Windows.UI.ViewManagement.UISettings";
    private const int Foreground = 1; // UIColorType_Foreground

    private static readonly Guid UISettings3Id = new("03021be4-5254-4781-8194-5168f7d06d7b");

    private readonly IUISettings3 settings;
    // Kept alive for as long as Windows may call it.
    private readonly ColourValuesChangedHandler handler;
    private readonly object reading = new();
    private readonly long token;
    private bool dark;
    private bool disposed;

    private WindowsAppColourMode()
    {
        settings = Activate();
        handler = new ColourValuesChangedHandler(this);
        var handlerPointer = Marshal.GetComInterfaceForObject(handler, typeof(IColourValuesChangedHandler));
        try
        {
            Marshal.ThrowExceptionForHR(settings.AddColorValuesChanged(handlerPointer, out token));
        }
        finally
        {
            Marshal.Release(handlerPointer);
        }

        // Read only once subscribed, and under the lock a report reads under, so a change during start is never lost.
        try
        {
            lock (reading)
            {
                dark = ReadDark();
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public event Action? Changed;

    public bool IsDark
    {
        get
        {
            lock (reading)
            {
                return dark;
            }
        }
    }

    /// <summary>
    /// Windows' reader for the rest of the run. Where Windows cannot give one, which S8 assumes it can, a mode fixed at
    /// light, the mode Windows gives apps until the user changes it, so the window still opens.
    /// </summary>
    public static IAppColourMode Open()
    {
        try
        {
            return new WindowsAppColourMode();
        }
        catch (Exception e) when (e is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException)
        {
            return new FixedLight();
        }
    }

    /// <summary>Withdraws the registration with Windows; no report follows.</summary>
    public void Dispose()
    {
        lock (reading)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
        }

        _ = settings.RemoveColorValuesChanged(token);
        Marshal.ReleaseComObject(settings);
    }

    private static IUISettings3 Activate()
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(ClassName, ClassName.Length, out var name));
        IntPtr instance;
        try
        {
            Marshal.ThrowExceptionForHR(RoActivateInstance(name, out instance));
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }

        try
        {
            var id = UISettings3Id;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(instance, in id, out var settings3));
            try
            {
                return (IUISettings3)Marshal.GetObjectForIUnknown(settings3);
            }
            finally
            {
                Marshal.Release(settings3);
            }
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    // Microsoft's test for a light colour (S8's page): a light foreground means apps are asked to be dark.
    private bool ReadDark()
    {
        Marshal.ThrowExceptionForHR(settings.GetColorValue(Foreground, out var colour));
        return (5 * colour.G) + (2 * colour.R) + colour.B > 8 * 128;
    }

    private void OnColourValuesChanged()
    {
        try
        {
            lock (reading)
            {
                if (disposed)
                {
                    return;
                }

                dark = ReadDark();
            }
        }
        catch (COMException)
        {
            // Unreadable this time: the mode stays as last read until the next report.
            return;
        }

        Changed?.Invoke();
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int RoActivateInstance(IntPtr activatableClassId, out IntPtr instance);

    [StructLayout(LayoutKind.Sequential)]
    private struct UIColor
    {
        public byte A;
        public byte R;
        public byte G;
        public byte B;
    }

    // IUISettings3 derives from IInspectable, whose three methods come first; they are never called here.
    [ComImport]
    [Guid("03021be4-5254-4781-8194-5168f7d06d7b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUISettings3
    {
        void GetIids();

        void GetRuntimeClassName();

        void GetTrustLevel();

        [PreserveSig]
        int GetColorValue(int desiredColor, out UIColor value);

        [PreserveSig]
        int AddColorValuesChanged(IntPtr handler, out long cookie);

        [PreserveSig]
        int RemoveColorValuesChanged(long cookie);
    }

    // TypedEventHandler<UISettings, Object>, whose interface identifier the same header gives.
    [ComImport]
    [Guid("2dbdba9d-20da-519d-9078-09f835bc5bc7")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IColourValuesChangedHandler
    {
        [PreserveSig]
        int Invoke(IntPtr sender, IntPtr args);
    }

    [ComVisible(true)]
    private sealed class ColourValuesChangedHandler(WindowsAppColourMode owner) : IColourValuesChangedHandler
    {
        public int Invoke(IntPtr sender, IntPtr args)
        {
            owner.OnColourValuesChanged();
            return 0;
        }
    }

    private sealed class FixedLight : IAppColourMode
    {
        public bool IsDark => false;

        public event Action? Changed
        {
            add { }
            remove { }
        }
    }
}
