using System.Text.Json;

namespace TranslationPortal.Window;

internal sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized)
{
    internal Rectangle Bounds => new(X, Y, Width, Height);
}

internal sealed class WindowPlacementFile(string folder)
{
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
    };

    private readonly string path = Path.Combine(folder, WindowPlacementNames.FileName);
    private readonly string replacement = Path.Combine(folder, WindowPlacementNames.Replacement);

    internal WindowPlacement? Read()
    {
        try
        {
            using var stream = File.OpenRead(path);
            // Five scalar fields fit comfortably in this limit, even with whitespace.
            if (stream.Length > 4096)
            {
                return null;
            }
            var saved = JsonSerializer.Deserialize<WindowPlacement>(stream, Format);
            return saved is { Width: > 0, Height: > 0 } ? saved : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    internal void Write(WindowPlacement placement)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.Delete(replacement);
            using (var stream = new FileStream(replacement, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, placement, Format);
            }
            File.Move(replacement, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Keep the committed record. A future save retries removal if the sibling is still locked.
            try
            {
                File.Delete(replacement);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
