using System.Collections.Concurrent;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace TranslationPortal;

/// <summary>
/// Where MisakiSharp's Japanese and Mandarin code, compiled into the app for transcript readings, opens its tables. They
/// are embedded once, in <c>TranslationPortal.EngineHost.dll</c> (R6, R9), so the app reads them from that file's
/// metadata, without loading it as an assembly or starting the engine host, and only when readings are first asked for.
/// </summary>
internal static class MisakiTables
{
    private static readonly ConcurrentDictionary<string, byte[]> Kept = new(StringComparer.Ordinal);

    public static Stream Open(string name) =>
        Kept.TryGetValue(name, out var bytes)
            ? new MemoryStream(bytes, writable: false)
            : throw new FileNotFoundException($"The table {name} was not read from the engine host's file.");

    /// <summary>
    /// Reads every one of <paramref name="names"/> from the host assembly at <paramref name="hostAssembly"/>; false, keeping
    /// none, when the file is absent, unreadable, or lacks one of them.
    /// </summary>
    public static bool TryRead(string hostAssembly, IReadOnlyCollection<string> names)
    {
        if (names.All(Kept.ContainsKey))
        {
            return true;
        }

        try
        {
            using var file = File.OpenRead(hostAssembly);
            using var image = new PEReader(file);
            if (!image.HasMetadata || image.PEHeaders.CorHeader is not { } header)
            {
                return false;
            }

            var metadata = image.GetMetadataReader();
            var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var handle in metadata.ManifestResources)
            {
                var resource = metadata.GetManifestResource(handle);
                var name = metadata.GetString(resource.Name);
                if (!resource.Implementation.IsNil || !names.Contains(name))
                {
                    continue;
                }

                // An embedded resource is its length, four bytes, then its bytes, at its offset in the resources directory.
                var reader = image.GetSectionData(header.ResourcesDirectory.RelativeVirtualAddress + (int)resource.Offset).GetReader();
                found[name] = reader.ReadBytes(reader.ReadInt32());
            }

            if (found.Count != names.Count)
            {
                return false;
            }

            foreach (var (name, bytes) in found)
            {
                Kept[name] = bytes;
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Lets go of the compressed copies once MisakiSharp has loaded what they hold.</summary>
    public static void Forget(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            Kept.TryRemove(name, out _);
        }
    }
}
