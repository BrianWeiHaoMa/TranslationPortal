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

    private const int HashDigits = 64;

    private const string DamagedReason =
        "The file is damaged, cut short, or not a TranslationPortal settings file, so nothing was imported.";

    private const string UnreadableReason =
        "The file holds something this version of TranslationPortal cannot read, so nothing was imported.";

    public static byte[] Encode(SettingsDocument document)
    {
        var text = SettingsJson.Write(document);
        var digits = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(SHA256.HashData(text)));
        return [.. text, (byte)'\n', .. digits];
    }

    /// <summary>
    /// Reads an export file whole (G31): its hash is checked first, then its version, before anything else of the document
    /// is read, so a later build's file is refused as that even when it holds values this build does not know. An earlier
    /// build's document is upgraded as it reads: a field it lacks takes its default, and it carries
    /// <paramref name="buildVersion"/>. Throws <see cref="ImportRefusedException"/> with the reason in the window's words.
    /// </summary>
    public static SettingsDocument Decode(byte[] bytes, Version buildVersion)
    {
        var cut = Array.LastIndexOf(bytes, (byte)'\n');
        if (cut < 0 || bytes.Length - cut - 1 != HashDigits)
        {
            throw new ImportRefusedException(DamagedReason);
        }

        var text = bytes[..cut];
        var digits = Encoding.ASCII.GetString(bytes, cut + 1, HashDigits);
        if (!string.Equals(digits, Convert.ToHexStringLower(SHA256.HashData(text)), StringComparison.Ordinal))
        {
            throw new ImportRefusedException(DamagedReason);
        }

        Version version;
        try
        {
            version = SettingsJson.ReadVersion(text);
        }
        catch (SettingsUnreadableException)
        {
            // The hash matched, so the file is whole but holds no document this build can read.
            throw new ImportRefusedException(UnreadableReason);
        }

        if (SettingsStore.IsLater(version, buildVersion))
        {
            throw new ImportRefusedException(
                $"The file was written by a later version of TranslationPortal ({version}), so nothing was imported. Update TranslationPortal to import it.");
        }

        SettingsDocument document;
        try
        {
            document = SettingsJson.Read(text, SettingsDocument.Defaults(buildVersion)) with { Version = buildVersion };
        }
        catch (SettingsUnreadableException)
        {
            throw new ImportRefusedException(UnreadableReason);
        }

        if (SettingsRules.Check(document) is { } reason)
        {
            throw new ImportRefusedException($"The file holds settings TranslationPortal cannot use, so nothing was imported: {reason}");
        }

        return document;
    }
}

/// <summary>An export file refused as an import; the message says why in the window's words, and nothing changed.</summary>
internal sealed class ImportRefusedException(string reason) : Exception(reason);
