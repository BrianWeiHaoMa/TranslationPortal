using System.Text;
using System.Text.RegularExpressions;
using MisakiSharp;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// A piece of transcript text with the reading shown over it, or none: the pieces of a text join back to it exactly, so
/// readings are display alone and the text copied or voiced stays the entry's own (G18).
/// </summary>
public sealed record ReadingPiece(string Text, string? Reading);

/// <summary>
/// Readings over transcript text: hiragana over each kanji run of Japanese, from UniDic's pronunciations through
/// MisakiSharp's tagger, and tone-marked pinyin over each hanzi of Mandarin Chinese, from the Kokoro v1.0 table through
/// MisakiSharp's segmentation, the very code and tables the voice model's front ends use. The tables are read from the
/// engine host's file the first time a language is asked for and kept for the run; without them a text is one piece.
/// </summary>
internal sealed class TranscriptReadings(string appFolder)
{
    private static readonly string[] JapaneseTables =
        ["MisakiSharp.ja_lexicon.tsv.gz", "MisakiSharp.ja_char_unk.tsv.gz", "MisakiSharp.ja_matrix_compact.bin.gz"];

    private static readonly string[] MandarinTables = ["MisakiSharp.zh_g2p.tsv.gz"];

    // MisakiSharp's tables are process-wide; each language loads once, or fails once and stays without readings.
    private static readonly Lock Gate = new();
    private static readonly Dictionary<Language, bool> Loaded = [];

    private readonly string hostAssembly = Path.Combine(appFolder, "TranslationPortal.EngineHost.dll");

    // Whether this instance's host file holds each language's tables, read once on its first ask.
    private readonly Dictionary<Language, bool> held = [];

    /// <summary>Whether a text in <paramref name="language"/> takes readings; Cantonese is not read as Mandarin.</summary>
    public static bool Reads(Language language) => language is Language.Japanese or Language.MandarinChinese;

    /// <summary>How many texts this instance has read: none until readings are first asked for.</summary>
    public int TextsRead { get; private set; }

    public IReadOnlyList<ReadingPiece> Read(string text, Language language)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextsRead++;
        if (!Reads(language) || text.Length == 0 || !Load(language))
        {
            return [new ReadingPiece(text, null)];
        }

        return Joined(language == Language.Japanese ? Japanese(text) : Mandarin(text));
    }

    private bool Load(Language language)
    {
        var tables = language == Language.Japanese ? JapaneseTables : MandarinTables;
        lock (Gate)
        {
            if (!held.TryGetValue(language, out var holds))
            {
                holds = held[language] = MisakiTables.TryRead(hostAssembly, tables);
            }

            if (!holds)
            {
                return false;
            }

            if (Loaded.TryGetValue(language, out var loaded))
            {
                MisakiTables.Forget(tables);
                return loaded;
            }

            try
            {
                _ = language == Language.Japanese ? JapaneseTagger.Parse("一").Count : ChineseG2P.Pinyin("一").Count;
                Loaded[language] = true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or FormatException or IndexOutOfRangeException or InvalidOperationException or KeyNotFoundException)
            {
                // A damaged table fails MisakiSharp's lazy load for good; the text stays readable as it is.
                Loaded[language] = false;
            }

            MisakiTables.Forget(tables);
            return Loaded[language];
        }
    }

    private static IEnumerable<ReadingPiece> Japanese(string text)
    {
        var at = 0;
        foreach (var word in JapaneseTagger.Parse(text))
        {
            // The tagger passes over spaces, so each word is found from where the last one ended.
            var start = text.IndexOf(word.Surface, at, StringComparison.Ordinal);
            if (start < 0 || word.Surface.Length == 0)
            {
                continue;
            }

            yield return new ReadingPiece(text[at..start], null);
            foreach (var piece in Furigana(word.Surface, word.Reading))
            {
                yield return piece;
            }

            at = start + word.Surface.Length;
        }

        yield return new ReadingPiece(text[at..], null);
    }

    /// <summary>
    /// A word's kanji runs, each with its share of the word's reading: its kana (okurigana, a prefix) are matched against
    /// the reading and carry none, so <c>入っ</c> read <c>ハイッ</c> gives <c>入</c> <c>はい</c>.
    /// </summary>
    internal static IEnumerable<ReadingPiece> Furigana(string surface, string? pronunciation)
    {
        var runs = Runs(surface);
        if (pronunciation is null || !runs.Any(run => run.Kanji))
        {
            return [new ReadingPiece(surface, null)];
        }

        var reading = Hiragana(pronunciation);
        var written = Written(reading);
        var pattern = "^" + string.Concat(runs.Select(run => run.Kanji ? "(.+?)" : Regex.Escape(Hiragana(run.Text)))) + "$";
        // UniDic gives pronunciations (トーキョー, ユー for 言う); a kana run written out (う) matches only once restored.
        var match = Regex.Match(reading, pattern);
        if (!match.Success)
        {
            match = Regex.Match(written, pattern);
        }

        if (!match.Success)
        {
            return runs.All(run => run.Kanji || IsKana(run.Text)) ? [new ReadingPiece(surface, written)] : [new ReadingPiece(surface, null)];
        }

        var pieces = new List<ReadingPiece>();
        var group = 1;
        foreach (var run in runs)
        {
            if (!run.Kanji)
            {
                pieces.Add(new ReadingPiece(run.Text, null));
                continue;
            }

            var captured = match.Groups[group++];
            pieces.Add(new ReadingPiece(run.Text, Restored(run.Text, written.Substring(captured.Index, captured.Length), reading.Substring(captured.Index, captured.Length))));
        }

        return pieces;
    }

    // The long vowel written out where UniDic's pronunciation marks it: おー is おう but for the few common kanji whose
    // reading starts with おお (大きい, 通り, 頬張る); 炎 ends with one. Other おお words show おう.
    private static string Restored(string kanji, string written, string pronounced) =>
        kanji == "炎" && pronounced == "ほのー" ? "ほのお"
        : pronounced.Length >= 2 && pronounced[1] == 'ー' && Vowel(pronounced[0]) == 'o' && "大多遠氷通頬十狼覆".Contains(kanji[0], StringComparison.Ordinal)
            ? written[0] + "お" + written[2..]
            : written;

    // Each ー after a kana becomes the kana its vowel is written with; the length stays, so positions match the pronunciation.
    private static string Written(string reading)
    {
        var chars = reading.ToCharArray();
        for (var i = 1; i < chars.Length; i++)
        {
            if (chars[i] == 'ー')
            {
                chars[i] = Vowel(chars[i - 1]) switch
                {
                    'a' => 'あ',
                    'i' or 'e' => 'い',
                    'u' or 'o' => 'う',
                    _ => 'ー',
                };
            }
        }

        return new string(chars);
    }

    private static char Vowel(char kana)
    {
        const string rows = "あかがさざただなはばぱまやらわゃぁ|いきぎしじちぢにひびぴみりぃ|うくぐすずつづぬふぶぷむゆるゅぅゔ|えけげせぜてでねへべぺめれぇ|おこごそぞとどのほぼぽもよろをょぉ";
        var row = rows.IndexOf(kana, StringComparison.Ordinal);
        return row < 0 ? '\0' : "aiueo"[rows[..row].Count(c => c == '|')];
    }

    private static string Hiragana(string text) =>
        string.Concat(text.Select(c => c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c));

    private static bool IsKana(string text) => text.All(c => c is >= 'ぁ' and <= 'ゖ' or >= 'ァ' and <= 'ヺ' or 'ー');

    private static bool IsKanji(char c) =>
        c is >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or >= '豈' and <= '﫿' or '々' or '〆' or 'ヶ' or 'ヵ'
        || char.IsSurrogate(c);

    private static List<(string Text, bool Kanji)> Runs(string surface)
    {
        var runs = new List<(string Text, bool Kanji)>();
        for (var i = 0; i < surface.Length;)
        {
            var kanji = IsKanji(surface[i]);
            var end = i + 1;
            while (end < surface.Length && IsKanji(surface[end]) == kanji)
            {
                end++;
            }

            runs.Add((surface[i..end], kanji));
            i = end;
        }

        return runs;
    }

    private static IEnumerable<ReadingPiece> Mandarin(string text)
    {
        for (var i = 0; i < text.Length;)
        {
            var end = i + 1;
            var hanzi = ChineseG2P.IsHanzi(text[i]);
            while (end < text.Length && ChineseG2P.IsHanzi(text[end]) == hanzi)
            {
                end++;
            }

            if (!hanzi)
            {
                yield return new ReadingPiece(text[i..end], null);
            }
            else
            {
                foreach (var (character, pinyin) in ChineseG2P.Pinyin(text[i..end]))
                {
                    yield return new ReadingPiece(character.ToString(), pinyin is null ? null : ToneMarked(pinyin));
                }
            }

            i = end;
        }
    }

    /// <summary>A tone-numbered syllable as written with its tone mark: <c>hao3</c> is <c>hǎo</c>, <c>lv4</c> <c>lǜ</c>, <c>de5</c> <c>de</c>.</summary>
    internal static string ToneMarked(string numbered)
    {
        var tone = numbered[^1] - '0';
        var syllable = (tone is >= 1 and <= 5 ? numbered[..^1] : numbered).Replace('v', 'ü');
        if (tone is < 1 or > 4)
        {
            return syllable;
        }

        // a or e takes the mark, o in ou, otherwise the last vowel; a syllabic m or n takes it when there is none.
        var at = syllable.IndexOfAny(['a', 'e']);
        if (at < 0)
        {
            at = syllable.Contains("ou", StringComparison.Ordinal) ? syllable.IndexOf('o', StringComparison.Ordinal) : syllable.LastIndexOfAny(['i', 'o', 'u', 'ü']);
        }

        if (at < 0)
        {
            at = syllable.LastIndexOfAny(['m', 'n']);
        }

        return at < 0 ? syllable : syllable.Insert(at + 1, "̄́̌̀"[tone - 1].ToString()).Normalize(NormalizationForm.FormC);
    }

    // Neighbouring pieces without a reading join, and empty ones go.
    private static List<ReadingPiece> Joined(IEnumerable<ReadingPiece> pieces)
    {
        var joined = new List<ReadingPiece>();
        foreach (var piece in pieces.Where(piece => piece.Text.Length > 0))
        {
            if (piece.Reading is null && joined.Count > 0 && joined[^1].Reading is null)
            {
                joined[^1] = new ReadingPiece(joined[^1].Text + piece.Text, null);
            }
            else
            {
                joined.Add(piece);
            }
        }

        return joined;
    }
}
