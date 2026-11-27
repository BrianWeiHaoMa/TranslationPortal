using System.Security.Cryptography;
using System.Text;

namespace TranslationPortal.Settings;

/// <summary>
/// The export file's form (State Export and import): the document's JSON text exactly as <see cref="SettingsJson"/> writes
/// <c>settings.json</c>, one line feed, and the lower-case hexadecimal SHA-256 of every byte before that line feed. The
/// JSON text has line ends of its own; the hash's line feed is the file's last.
/// </summary>
internal static class SettingsExportFile
{
    /// <summary>The extension the window suggests for an export file.</summary>
    public const string Extension = ".tpsettings";

    public static byte[] Encode(SettingsDocument document)
    {
        var text = SettingsJson.Write(document);
        var digits = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(SHA256.HashData(text)));
        return [.. text, (byte)'\n', .. digits];
    }
}
