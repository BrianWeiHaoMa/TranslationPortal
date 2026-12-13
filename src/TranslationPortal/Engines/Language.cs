namespace TranslationPortal.Engines;

/// <summary>
/// A language an engine can offer, named by its short code wherever it is stored. Declared in the order every list of
/// languages shows them.
/// </summary>
public enum Language
{
    English,
    Japanese,
    MandarinChinese,
    Korean,
    Spanish,
    BrazilianPortuguese,
    French,
    German,
    Russian,
    Italian,
    Polish,
    Turkish,
    Vietnamese,
    Indonesian,
    Dutch,
    Hindi,
    Cantonese,
    Filipino,
}

public static class LanguageNames
{
    // The one table of stored names and of the name said in words; both directions read it.
    private static readonly (Language Value, string Name, string Words)[] Table =
    [
        (Language.English, "en", "English"),
        (Language.Japanese, "ja", "Japanese"),
        (Language.MandarinChinese, "zh", "Mandarin Chinese"),
        (Language.Korean, "ko", "Korean"),
        (Language.Spanish, "es", "Spanish"),
        // `pt` is Brazilian Portuguese, as `zh` is Mandarin Chinese.
        (Language.BrazilianPortuguese, "pt", "Brazilian Portuguese"),
        (Language.French, "fr", "French"),
        (Language.German, "de", "German"),
        (Language.Russian, "ru", "Russian"),
        (Language.Italian, "it", "Italian"),
        (Language.Polish, "pl", "Polish"),
        (Language.Turkish, "tr", "Turkish"),
        (Language.Vietnamese, "vi", "Vietnamese"),
        (Language.Indonesian, "id", "Indonesian"),
        (Language.Dutch, "nl", "Dutch"),
        (Language.Hindi, "hi", "Hindi"),
        (Language.Cantonese, "yue", "Cantonese"),
        (Language.Filipino, "fil", "Filipino"),
    ];

    public static string Name(this Language language) => Entry(language).Name;

    /// <summary>The language's name as the window says it.</summary>
    public static string Words(this Language language) => Entry(language).Words;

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

    private static (Language Value, string Name, string Words) Entry(Language language)
    {
        foreach (var entry in Table)
        {
            if (entry.Value == language)
            {
                return entry;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(language), language, "Not a known value.");
    }
}
