using System.Text;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Writes a copy of a GGUF model file with string metadata set (GGUF version 3): each key/value is rewritten, the tensor
/// descriptions kept as they are, and the tensor data moved to the file's alignment after the longer header.
/// </summary>
internal static class GgufMetadata
{
    private const uint StringType = 8;
    private const uint ArrayType = 9;

    public static void Write(string source, string target, IReadOnlyDictionary<string, string> set)
    {
        var bytes = File.ReadAllBytes(source);
        var at = 0;
        if (Encoding.ASCII.GetString(bytes, 0, 4) != "GGUF")
        {
            throw new InvalidDataException($"{source} is not a GGUF file.");
        }

        at = 4;
        var version = Read<uint>(bytes, ref at);
        var tensorCount = Read<ulong>(bytes, ref at);
        var valueCount = Read<ulong>(bytes, ref at);
        var kept = new List<(string Key, byte[] Bytes)>();
        var alignment = 32u;
        for (var i = 0ul; i < valueCount; i++)
        {
            var start = at;
            var key = ReadString(bytes, ref at);
            var type = Read<uint>(bytes, ref at);
            if (key == "general.alignment")
            {
                alignment = BitConverter.ToUInt32(bytes, at);
            }

            SkipValue(bytes, ref at, type);
            kept.Add((key, bytes[start..at]));
        }

        var tensorsStart = at;
        for (var i = 0ul; i < tensorCount; i++)
        {
            ReadString(bytes, ref at);
            var dimensions = Read<uint>(bytes, ref at);
            at += (int)dimensions * sizeof(ulong) + sizeof(uint) + sizeof(ulong);
        }

        var tensors = bytes[tensorsStart..at];
        var data = bytes[Aligned(at, alignment)..];

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(Encoding.ASCII.GetBytes("GGUF"));
        writer.Write(version);
        writer.Write(tensorCount);
        var values = kept.Where(value => !set.ContainsKey(value.Key)).ToList();
        writer.Write((ulong)(values.Count + set.Count));
        foreach (var value in values)
        {
            writer.Write(value.Bytes);
        }

        foreach (var (key, value) in set)
        {
            WriteString(writer, key);
            writer.Write(StringType);
            WriteString(writer, value);
        }

        writer.Write(tensors);
        writer.Write(new byte[Aligned((int)output.Position, alignment) - (int)output.Position]);
        writer.Write(data);
        writer.Flush();
        File.WriteAllBytes(target, output.ToArray());
    }

    private static int Aligned(int offset, uint alignment) => (int)((offset + alignment - 1) / alignment * alignment);

    private static T Read<T>(byte[] bytes, ref int at) where T : unmanaged
    {
        var value = System.Runtime.InteropServices.MemoryMarshal.Read<T>(bytes.AsSpan(at));
        at += System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        return value;
    }

    private static string ReadString(byte[] bytes, ref int at)
    {
        var length = (int)Read<ulong>(bytes, ref at);
        var text = Encoding.UTF8.GetString(bytes, at, length);
        at += length;
        return text;
    }

    private static void WriteString(BinaryWriter writer, string text)
    {
        var encoded = Encoding.UTF8.GetBytes(text);
        writer.Write((ulong)encoded.Length);
        writer.Write(encoded);
    }

    private static void SkipValue(byte[] bytes, ref int at, uint type)
    {
        switch (type)
        {
            case StringType:
                ReadString(bytes, ref at);
                break;
            case ArrayType:
                var element = Read<uint>(bytes, ref at);
                var count = Read<ulong>(bytes, ref at);
                for (var i = 0ul; i < count; i++)
                {
                    SkipValue(bytes, ref at, element);
                }

                break;
            default:
                // uint8, int8, uint16, int16, uint32, int32, float32, bool, uint64, int64, float64.
                at += type switch { 0 or 1 or 7 => 1, 2 or 3 => 2, 4 or 5 or 6 => 4, 10 or 11 or 12 => 8, _ => throw new InvalidDataException($"GGUF type {type}.") };
                break;
        }
    }
}
