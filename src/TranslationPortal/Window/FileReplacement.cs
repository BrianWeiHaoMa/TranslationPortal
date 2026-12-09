namespace TranslationPortal.Window;

/// <summary>
/// Replaces one of Window's own files whole (S4): the new bytes go into a file of their own beside it, which is closed and
/// then moved over the target, so a kill at any moment leaves the old file or the new one whole under the target's name.
/// </summary>
internal static class FileReplacement
{
    /// <summary>False when the folder, the file beside the target, or the move failed; the target is then as it was.</summary>
    public static bool TryReplace(string target, string replacement, ReadOnlySpan<byte> bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // Deleted first, so the new bytes always go into a file of their own; one a kill left is never read.
            File.Delete(replacement);
            using (var stream = new FileStream(replacement, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
            }

            File.Move(replacement, target, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(replacement);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Left for the next replacement, which deletes it first.
            }

            return false;
        }
    }
}
