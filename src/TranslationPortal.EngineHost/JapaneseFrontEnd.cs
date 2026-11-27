using MisakiSharp;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Kokoro's Japanese front end (S11, Foundations Local inference): MisakiSharp's, over UniDic, after the app's own number
/// reading, with Latin-script words said by the English front end. Kokoro's Japanese voices are named <c>j…</c>.
/// </summary>
public sealed class JapaneseFrontEnd
{
    private readonly EnglishFrontEnd english;

    private JapaneseFrontEnd(EnglishFrontEnd english) => this.english = english;

    /// <summary>Loads the dictionary, its character tables and its connection costs, so no step waits on them.</summary>
    public static JapaneseFrontEnd Load(EnglishFrontEnd english)
    {
        var front = new JapaneseFrontEnd(english);
        _ = front.Phonemes("準備ができた。", "jf_alpha");
        return front;
    }

    /// <summary>
    /// <paramref name="text"/> as the phonemes <paramref name="voice"/> speaks, numbers in words; null when the voice is not
    /// a Japanese one, or a word cannot be said, since the translation shown must be what is voiced (G18).
    /// </summary>
    public string? Phonemes(string text, string voice) =>
        voice.StartsWith('j') && LatinWords.Prepared(text) is { } prepared
            ? LatinWords.Phonemes(SpokenNumbers.Japanese(prepared), english, JapaneseG2P.Phonemize)
            : null;
}
