using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// What a file shipped in the app folder holds as a .NET assembly, read from its metadata without loading it: its
/// embedded resources, its types (a nested one as <c>Outer/Inner</c>) and its methods (<c>Type.Method</c>). A native
/// library holds none.
/// </summary>
internal sealed class ShippedAssembly
{
    private readonly string path;
    private readonly Dictionary<string, (long Offset, int Length)> resources;

    private ShippedAssembly(string path, Dictionary<string, (long, int)> resources, IReadOnlyList<string> types, IReadOnlyList<string> methods)
    {
        this.path = path;
        this.resources = resources;
        Types = types;
        Methods = methods;
    }

    internal IReadOnlyCollection<string> Resources => resources.Keys;

    internal IReadOnlyList<string> Types { get; }

    internal IReadOnlyList<string> Methods { get; }

    internal static ShippedAssembly Read(string path)
    {
        // Read lazily: the folder holds native libraries of hundreds of megabytes, which have no metadata.
        using var pe = new PEReader(File.OpenRead(path));
        if (!pe.HasMetadata)
        {
            return new(path, [], [], []);
        }

        var metadata = pe.GetMetadataReader();
        pe.PEHeaders.TryGetDirectoryOffset(pe.PEHeaders.CorHeader!.ResourcesDirectory, out var directory);
        Dictionary<string, (long, int)> resources = [];
        foreach (var handle in metadata.ManifestResources)
        {
            var resource = metadata.GetManifestResource(handle);
            if (!resource.Implementation.IsNil)
            {
                continue;
            }

            // An embedded resource is its 4-byte length, then its bytes, at its offset in the resources directory.
            var at = directory + resource.Offset;
            resources[metadata.GetString(resource.Name)] = (at + sizeof(int), pe.GetEntireImage().GetReader((int)at, sizeof(int)).ReadInt32());
        }

        List<string> types = [];
        List<string> methods = [];
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            var name = Name(metadata, type);
            types.Add(name);
            methods.AddRange(type.GetMethods().Select(method => name + "." + metadata.GetString(metadata.GetMethodDefinition(method).Name)));
        }

        return new(path, resources, types, methods);
    }

    /// <summary>The lines of the gzip-compressed text resource <paramref name="name"/>.</summary>
    internal IEnumerable<string> GzipLines(string name) => LinesOf(new GZipStream(new MemoryStream(Bytes(name)), CompressionMode.Decompress));

    /// <summary>The lines of the plain UTF-8 text resource <paramref name="name"/>.</summary>
    internal IEnumerable<string> Lines(string name) => LinesOf(new MemoryStream(Bytes(name)));

    private static IEnumerable<string> LinesOf(Stream text)
    {
        using var reader = new StreamReader(text, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    private byte[] Bytes(string name)
    {
        var (offset, length) = resources[name];
        var bytes = new byte[length];
        using var file = File.OpenRead(path);
        file.Position = offset;
        file.ReadExactly(bytes);
        return bytes;
    }

    private static string Name(MetadataReader metadata, TypeDefinition type)
    {
        var own = metadata.GetString(type.Name);
        if (type.GetDeclaringType() is { IsNil: false } outer)
        {
            return Name(metadata, metadata.GetTypeDefinition(outer)) + "/" + own;
        }

        var space = metadata.GetString(type.Namespace);
        return space.Length == 0 ? own : space + "." + own;
    }
}
