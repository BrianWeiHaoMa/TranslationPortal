namespace TranslationPortal.Engines;

/// <summary>Stores the protected key as a whole file in the app's data directory.</summary>
internal sealed class GeminiKeyFile(string folder)
{
    /// <summary>The key file's name in the data folder, and the name of the file about to replace it.</summary>
    internal static readonly string[] Names = ["gemini.key", "gemini.key.new"];

    private readonly string path = Path.Combine(folder, Names[0]);
    private readonly string replacementPath = Path.Combine(folder, Names[1]);

    internal byte[]? Read()
    {
        // A locked replacement can be cleared on the next open or change. The committed key stays usable.
        TryDelete(replacementPath);
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    internal bool TryReplace(ReadOnlySpan<byte> protectedKey)
    {
        if (!TryDelete(replacementPath))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(folder);
            using (var replacement = new FileStream(replacementPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                replacement.Write(protectedKey);
            }

            File.Move(replacementPath, path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Startup or the next file change retries cleanup. Read uses only the final file.
            TryDelete(replacementPath);
            return false;
        }
    }

    internal bool TryRemove() => TryDelete(replacementPath) && TryDelete(path);

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
