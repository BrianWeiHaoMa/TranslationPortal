using System.Security.Cryptography;

namespace TranslationPortal.Engines;

internal interface ICloudKeyProtection
{
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] protectedKey);
}

internal sealed class WindowsKeyProtection : ICloudKeyProtection
{
    public byte[] Protect(byte[] plaintext) => ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] protectedKey) => ProtectedData.Unprotect(protectedKey, null, DataProtectionScope.CurrentUser);
}

/// <summary>Stores one provider's protected key as a whole file, under that provider's own name, in the app's data directory.</summary>
internal sealed class CloudKeyFile(string folder, CloudProvider provider)
{
    private readonly string path = Path.Combine(folder, provider.KeyFileName);
    private readonly string replacementPath = Path.Combine(folder, provider.ReplacementFileName);

    internal byte[]? Read()
    {
        // A locked replacement can be cleared on the next open or change. The committed key stays usable.
        TryDelete(replacementPath);
        return ReadCommitted();
    }

    internal byte[]? ReadCommitted()
    {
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
