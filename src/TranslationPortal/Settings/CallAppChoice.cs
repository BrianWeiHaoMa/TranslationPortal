namespace TranslationPortal.Settings;

/// <summary>
/// A chosen call app: its executable's path and the product and company names its version information gives
/// (Composition Audio, G13, P2).
/// </summary>
public sealed record CallAppChoice(string Path, string ProductName, string CompanyName)
{
    /// <summary>
    /// The one display name used wherever a call app is said in words: <see cref="ProductName"/> when non-whitespace,
    /// otherwise the file name from <see cref="Path"/>.
    /// </summary>
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ProductName))
            {
                return ProductName.Trim();
            }

            var fileName = System.IO.Path.GetFileName(Path);
            return string.IsNullOrEmpty(fileName) ? Path : fileName;
        }
    }
}
