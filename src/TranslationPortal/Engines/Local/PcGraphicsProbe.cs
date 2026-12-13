using System.Runtime.InteropServices;

namespace TranslationPortal.Engines;

/// <summary>One hardware graphics adapter as Windows lists it: its name, its PCI vendor, and its dedicated memory in bytes.</summary>
internal sealed record GraphicsAdapter(string Name, uint VendorId, long DedicatedBytes);

/// <summary>
/// This PC's graphics as read before a download: its hardware adapters and whether NVIDIA's display driver, which
/// installs <c>nvcuda.dll</c>, is present. A probe that could not read them gives null instead.
/// </summary>
internal sealed record PcGraphics(IReadOnlyList<GraphicsAdapter> Adapters, bool CudaDriverInstalled)
{
    internal const uint NvidiaVendorId = 0x10DE;

    // A card sold as 12 GB reports a few hundred megabytes less, the firmware's reserve, so a card is counted in whole
    // gibibytes, rounded: 12,280 MiB is a 12 GB card, 11,264 MiB is not.
    private const double Gibibyte = 1 << 30;
    private const int HighQualityGibibytes = 12;

    /// <summary>The adapter the local engine's card builds would use: the NVIDIA adapter with the most memory, or none.</summary>
    internal GraphicsAdapter? NvidiaCard => Adapters.Where(adapter => adapter.VendorId == NvidiaVendorId).MaxBy(adapter => adapter.DedicatedBytes);

    /// <summary>An NVIDIA adapter with its driver: the card builds can serve on it.</summary>
    internal bool HasUsableNvidiaCard => CudaDriverInstalled && NvidiaCard is not null;

    /// <summary>
    /// The set recommended for <paramref name="graphics"/> (P3): Standard under 12 GB or with no usable NVIDIA card,
    /// otherwise High quality.
    /// </summary>
    internal static LocalModelSet Recommend(PcGraphics? graphics) =>
        graphics is { HasUsableNvidiaCard: true, NvidiaCard: { } card } && Math.Round(card.DedicatedBytes / Gibibyte) >= HighQualityGibibytes
            ? LocalModelPresets.HighQuality
            : LocalModelPresets.Standard;
}

/// <summary>Reads this PC's graphics; checks stand a scripted one here (R8).</summary>
internal interface IPcGraphicsProbe
{
    /// <summary>What Windows says of this PC's graphics, read now; null when it could not be read.</summary>
    PcGraphics? Read();
}

/// <summary>A probe read once, at its first use, and remembered for the run: the start and the window judge the same reading.</summary>
internal sealed class PcGraphicsReadOnce(IPcGraphicsProbe probe) : IPcGraphicsProbe
{
    private readonly Lazy<PcGraphics?> reading = new(probe.Read);

    public PcGraphics? Read() => reading.Value;
}

/// <summary>
/// Reads the adapters through DXGI (<c>IDXGIFactory1::EnumAdapters1</c>, <c>IDXGIAdapter1::GetDesc1</c>), skipping software
/// adapters, and NVIDIA's driver by the presence of <c>nvcuda.dll</c> in System32: never loading it, so no CUDA code runs
/// in the main process (S10).
/// </summary>
internal sealed class WindowsGraphicsProbe : IPcGraphicsProbe
{
    private const uint SoftwareAdapter = 0x2; // DXGI_ADAPTER_FLAG_SOFTWARE, dxgi.h
    private const int NotFound = unchecked((int)0x887A0002); // DXGI_ERROR_NOT_FOUND, winerror.h

    // The Microsoft Basic Render Driver, Windows' software rasterizer, by its documented ids: some PCs list it without the
    // software flag.
    private const uint MicrosoftVendorId = 0x1414;
    private const uint BasicRenderDeviceId = 0x8C;

    public PcGraphics? Read()
    {
        try
        {
            var factoryId = typeof(IDXGIFactory1).GUID;
            Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref factoryId, out var factory));
            try
            {
                List<GraphicsAdapter> adapters = [];
                for (var index = 0u; ; index++)
                {
                    var found = factory.EnumAdapters1(index, out var adapter);
                    if (found == NotFound)
                    {
                        break;
                    }

                    Marshal.ThrowExceptionForHR(found);
                    try
                    {
                        Marshal.ThrowExceptionForHR(adapter.GetDesc1(out var description));
                        if ((description.Flags & SoftwareAdapter) == 0 &&
                            (description.VendorId, description.DeviceId) != (MicrosoftVendorId, BasicRenderDeviceId))
                        {
                            adapters.Add(new(description.Description, description.VendorId, (long)description.DedicatedVideoMemory));
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(adapter);
                    }
                }

                return new(adapters, File.Exists(Path.Combine(Environment.SystemDirectory, "nvcuda.dll")));
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch (Exception error) when (error is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidCastException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 factory);

    // dxgi.h: IDXGIObject's four methods, then IDXGIFactory's five, then IDXGIFactory1's; only EnumAdapters1 is called.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        void SetPrivateData();
        void SetPrivateDataInterface();
        void GetPrivateData();
        void GetParent();
        void EnumAdapters();
        void MakeWindowAssociation();
        void GetWindowAssociation();
        void CreateSwapChain();
        void CreateSoftwareAdapter();

        [PreserveSig]
        int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
    }

    // dxgi.h: IDXGIObject's four methods, then IDXGIAdapter's three, then IDXGIAdapter1's GetDesc1.
    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        void SetPrivateData();
        void SetPrivateDataInterface();
        void GetPrivateData();
        void GetParent();
        void EnumOutputs();
        void GetDesc();
        void CheckInterfaceSupport();

        [PreserveSig]
        int GetDesc1(out AdapterDescription description);
    }

    // DXGI_ADAPTER_DESC1, dxgi.h.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint Flags;
    }
}
