namespace TranslationPortal.Engines;

/// <summary>A language an engine can offer, named <c>en</c>, <c>ja</c>, or <c>zh</c> wherever it is stored.</summary>
public enum Language
{
    English,
    Japanese,
    MandarinChinese,
}

public static class LanguageNames
{
    // The one table of stored names; both directions read it.
    private static readonly (Language Value, string Name)[] Table =
    [
        (Language.English, "en"),
        (Language.Japanese, "ja"),
        (Language.MandarinChinese, "zh"),
    ];

    public static string Name(this Language language) =>
        Table.FirstOrDefault(entry => entry.Value == language).Name
        ?? throw new ArgumentOutOfRangeException(nameof(language), language, "Not a known value.");

    public static bool TryParse(string? name, out Language language)
    {
        foreach (var entry in Table)
        {
            if (entry.Name == name)
            {
                language = entry.Value;
                return true;
            }
        }

        language = default;
        return false;
    }
}
