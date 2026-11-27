using MisakiSharp;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Kokoro's Mandarin front end (S11, Foundations Local inference): MisakiSharp's Kokoro v1.0 one, which Kokoro v1.0's
/// Mandarin voices were trained on, over jieba's and pypinyin's data and not the v1.1 table R9 excludes, after the app's own
/// number reading, with Latin-script words said by the English front end. Kokoro's Mandarin voices are named <c>z…</c>.
/// </summary>
public sealed class MandarinFrontEnd
{
    private readonly EnglishFrontEnd english;

    private MandarinFrontEnd(EnglishFrontEnd english) => this.english = english;

    /// <summary>Loads the pinyin and word tables, so no step waits on them.</summary>
    public static MandarinFrontEnd Load(EnglishFrontEnd english)
    {
        var front = new MandarinFrontEnd(english);
        _ = front.Phonemes("准备好了。", "zf_xiaobei");
        return front;
    }

    /// <summary>
    /// <paramref name="text"/> as the phonemes <paramref name="voice"/> speaks, numbers in words; null when the voice is not
    /// a Mandarin one, or a character cannot be said (a hanzi the table lacks, or another script's letter), since the
    /// translation shown must be what is voiced (G18).
    /// </summary>
    public string? Phonemes(string text, string voice) =>
        voice.StartsWith('z') && LatinWords.Prepared(text) is { } prepared
            ? LatinWords.Phonemes(SpokenNumbers.Mandarin(prepared.Replace('〇', '零')), english, Hanzi)
            : null;

    // The copied front end passes over a hanzi its table lacks and passes on any other letter or number raw, as 〇 outside
    // its range, which is therefore read as 零.
    private static string? Hanzi(string run) =>
        run.All(symbol => ChineseG2P.IsHanzi(symbol) ? ChineseG2P.Knows(symbol) : !char.IsLetterOrDigit(symbol) && !char.IsNumber(symbol))
            ? ChineseG2P.PhonemizeLegacy(run)
            : null;
}
