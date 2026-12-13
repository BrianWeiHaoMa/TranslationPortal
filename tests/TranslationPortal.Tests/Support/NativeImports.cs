using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The libraries a native library shipped in the app folder imports, read from its import and delay-load tables without
/// loading it, and where Windows would find each when the library is loaded by full path: in the library's own folder,
/// or among Windows' own libraries.
/// </summary>
internal static class NativeImports
{
    /// <summary>
    /// The one library outside Windows and the app folder a shipped build may import: the CUDA driver library NVIDIA's
    /// display driver installs in System32 (P5).
    /// </summary>
    internal const string DisplayDriverLibrary = "nvcuda.dll";

    private static readonly Lazy<HashSet<string>> KnownLibraries = new(() =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\KnownDLLs")!;
        return key.GetValueNames().Select(name => key.GetValue(name) as string).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
    });

    /// <summary>Whether <paramref name="path"/> is built for x64, the only processor the app ships for.</summary>
    internal static bool IsX64(string path)
    {
        using var pe = new PEReader(File.OpenRead(path));
        return pe.PEHeaders.CoffHeader.Machine == Machine.Amd64;
    }

    /// <summary>The names of the libraries <paramref name="path"/> imports, delay-loaded ones included.</summary>
    internal static IReadOnlyList<string> Of(string path)
    {
        // Read lazily: CUDA libraries run to hundreds of megabytes.
        using var pe = new PEReader(File.OpenRead(path));
        var header = pe.PEHeaders.PEHeader!;
        List<string> names = [];
        // IMAGE_IMPORT_DESCRIPTOR: 20 bytes, the library's name at offset 12, ended by a zeroed entry.
        names.AddRange(Names(pe, header.ImportTableDirectory, entrySize: 20, nameOffset: 12));
        // The delay-load descriptor: 32 bytes, the library's name at offset 4, ended by a zeroed entry.
        names.AddRange(Names(pe, header.DelayImportTableDirectory, entrySize: 32, nameOffset: 4));
        return names;
    }

    /// <summary>
    /// Whether Windows finds <paramref name="import"/> for a library in <paramref name="folder"/> loaded by full path on a
    /// PC with nothing installed but Windows and the display driver: a file in that folder, a library of that name the
    /// process loaded by path before it (<paramref name="loadedBefore"/>), which Windows takes without searching, an API
    /// set, or one of Windows' known libraries, which it always loads from System32, and which this Windows loads.
    /// </summary>
    internal static bool Resolves(string import, string folder, IEnumerable<string>? loadedBefore = null) =>
        import.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, Path.VolumeSeparatorChar]) < 0
        && (File.Exists(Path.Combine(folder, import))
            || (loadedBefore ?? []).Any(library => string.Equals(Path.GetFileName(library), import, StringComparison.OrdinalIgnoreCase) && File.Exists(library))
            || string.Equals(import, DisplayDriverLibrary, StringComparison.OrdinalIgnoreCase)
            || ((import.StartsWith("api-ms-win-", StringComparison.OrdinalIgnoreCase)
                 || import.StartsWith("ext-ms-", StringComparison.OrdinalIgnoreCase)
                 || KnownLibraries.Value.Contains(import))
                && LoadsFromSystem32(import)));

    private static bool LoadsFromSystem32(string library)
    {
        const uint SearchSystem32 = 0x00000800;
        var handle = LoadLibraryEx(library, IntPtr.Zero, SearchSystem32);
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        FreeLibrary(handle);
        return true;
    }

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string name, IntPtr file, uint flags);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr module);

    private static IEnumerable<string> Names(PEReader pe, DirectoryEntry table, int entrySize, int nameOffset)
    {
        if (table.Size == 0)
        {
            return [];
        }

        var reader = pe.GetSectionData(table.RelativeVirtualAddress).GetReader();
        List<string> names = [];
        while (true)
        {
            var entry = reader.ReadBytes(entrySize);
            if (entry.All(value => value == 0))
            {
                return names;
            }

            var nameAddress = BitConverter.ToInt32(entry, nameOffset);
            var name = pe.GetSectionData(nameAddress).GetReader();
            var text = new StringBuilder();
            for (var value = name.ReadByte(); value != 0; value = name.ReadByte())
            {
                text.Append((char)value);
            }

            names.Add(text.ToString());
        }
    }
}
