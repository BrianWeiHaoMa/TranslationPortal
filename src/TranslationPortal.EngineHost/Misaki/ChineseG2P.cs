// Copied from MisakiSharp (https://github.com/Lyrcaxis/MisakiSharp) at commit beb91a9, Apache-2.0; see
// MisakiSharp.LICENSE.txt and MisakiSharp.NOTICE.txt beside it. Changed by TranslationPortal: only the Kokoro v1.0 front
// end and its table, zh_g2p.tsv.gz, remain; the v1.1 front end, its table built from CC-CEDICT (zh_g2p_v2.tsv.gz) and its
// segmentation tables are removed (R9); Knows is added, and IsHanzi, DigitsToHanzi and
// IntegerToHanzi made internal, so the app can refuse a hanzi it cannot say and read numbers by the same routine; its table
// opens through TranslationPortal.MisakiTables, and Pinyin gives the readings the app shows over transcript text, through
// the same phrase lookup as WordToIpa.
#nullable disable
namespace MisakiSharp;

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

/// <summary> Native hanzi-to-phoneme frontend for Chinese, ported from misaki (Kokoro's official G2P), bypassing espeak entirely. </summary>
/// <remarks>
/// <see cref="PhonemizeLegacy"/> keeps the v1.0-era frontend (tone-arrow IPA, no sandhi) that Kokoro v1.0's zh voices were trained on.
/// </remarks>
public static partial class ChineseG2P {
    static StreamReader OpenTable(string name)
        => new(new GZipStream(TranslationPortal.MisakiTables.Open($"MisakiSharp.{name}"), CompressionMode.Decompress), Encoding.UTF8);

    #region Kokoro v1.0 legacy frontend (misaki 0.7.12)

    static readonly Lazy<(Dictionary<string, string[]> hanziToPinyin, Dictionary<string, string> pinyinToIpa, Dictionary<string, double> wordLogFreq, double logTotal, int maxPhraseLength, int maxWordLength)> legacy = new(() => {
        var (hanziToPinyin, pinyinToIpa, wordLogFreq) = (new Dictionary<string, string[]>(), new Dictionary<string, string>(), new Dictionary<string, double>());
        var (logTotal, maxPhraseLength, maxWordLength) = (0.0, 1, 1);
        using var reader = OpenTable("zh_g2p.tsv.gz");
        while (reader.ReadLine() is string line) {
            var (key, value) = (line[..line.IndexOf('\t')], line[(line.IndexOf('\t') + 1)..]);
            if (key == "@@") { logTotal = Math.Log(double.Parse(value)); }
            else if (key[0] == '#') { pinyinToIpa[key[1..]] = value; }
            else if (key[0] == '@') { wordLogFreq[key[1..]] = Math.Log(double.Parse(value)); maxWordLength = Math.Max(maxWordLength, key.Length - 1); }
            else { hanziToPinyin[key] = value.Split(' '); maxPhraseLength = Math.Max(maxPhraseLength, key.Length); }
        }
        return (hanziToPinyin, pinyinToIpa, wordLogFreq, logTotal, maxPhraseLength, maxWordLength);
    });

    /// <summary> Converts the text to v1.0-style tone-marked IPA (e.g. "你好" -> "ni↓xau↓"), leaving non-hanzi parts untouched. </summary>
    /// <remarks> Word boundaries become spaces, and matching the widest known phrase within each word resolves polyphones (e.g. 行 in 银行 vs 行走). </remarks>
    public static string PhonemizeLegacy(string text) {
        text = ConvertNumbers(NormalizePunctuation(text));
        var sb = new StringBuilder();
        for (int i = 0; i < text.Length;) {
            if (!IsHanzi(text[i])) { sb.Append(text[i++]); continue; }
            int runEnd = i + 1;
            while (runEnd < text.Length && IsHanzi(text[runEnd])) { runEnd++; }
            foreach (var word in Segment(text[i..runEnd])) { sb.Append(WordToIpa(word)).Append(' '); }
            i = runEnd;
        }
        var phonemes = WordSpaceBeforePunctuation.Replace(sb.ToString(), "$1");
        return MultiSpace.Replace(phonemes, " ").Trim();
    }

    /// <summary> Splits a hanzi run into words over the max-probability path of jieba's frequency dictionary, just like jieba does. </summary>
    static List<string> Segment(string run) {
        var (wordLogFreq, logTotal, maxWordLength) = (legacy.Value.wordLogFreq, legacy.Value.logTotal, legacy.Value.maxWordLength);
        var (best, splitAt) = (new double[run.Length + 1], new int[run.Length + 1]);
        for (int i = run.Length - 1; i >= 0; i--) {
            (best[i], splitAt[i]) = (double.NegativeInfinity, i + 1);
            for (int length = 1; length <= Math.Min(maxWordLength, run.Length - i); length++) {
                bool isKnown = wordLogFreq.TryGetValue(run.Substring(i, length), out var logFreq);
                if (!isKnown && length > 1) { continue; }
                var score = (isKnown ? logFreq : 0) - logTotal + best[i + length];
                if (score > best[i]) { (best[i], splitAt[i]) = (score, i + length); }
            }
        }
        var words = new List<string>();
        for (int i = 0; i < run.Length; i = splitAt[i]) { words.Add(run[i..splitAt[i]]); }
        return words;
    }

    /// <summary> Each hanzi of the run with its tone-numbered pinyin as <see cref="PhonemizeLegacy"/> resolves it (e.g. "银行" -> yin2, hang2), null for one the table lacks; for display, not speech. </summary>
    internal static List<(char Hanzi, string Pinyin)> Pinyin(string run) {
        var readings = new List<(char, string)>();
        foreach (var word in Segment(run)) {
            foreach (var (phrase, pinyins) in Phrases(word)) {
                for (int k = 0; k < phrase.Length; k++) { readings.Add((phrase[k], pinyins is { } known && k < known.Length ? known[k] : null)); }
            }
        }
        return readings;
    }

    /// <summary> The widest known phrase at each point of the word, with its pinyins (null for a hanzi the table lacks): the one polyphone rule speech and display share. </summary>
    static IEnumerable<(string Phrase, string[] Pinyins)> Phrases(string word) {
        for (int i = 0; i < word.Length;) {
            int length = Math.Min(legacy.Value.maxPhraseLength, word.Length - i);
            while (length > 1 && !legacy.Value.hanziToPinyin.ContainsKey(word.Substring(i, length))) { length--; }
            yield return (word.Substring(i, length), legacy.Value.hanziToPinyin.GetValueOrDefault(word.Substring(i, length)));
            i += length;
        }
    }

    static string WordToIpa(string word) {
        var sb = new StringBuilder();
        foreach (var (_, pinyins) in Phrases(word)) {
            if (pinyins is not null)
                foreach (var pinyin in pinyins) { sb.Append(legacy.Value.pinyinToIpa[pinyin]); }
        }
        return sb.ToString();
    }

    /// <summary> Converts full-width CJK punctuation to the vocab-known ASCII equivalents, as misaki does. </summary>
    static string NormalizePunctuation(string text) => text
        .Replace("、", ", ").Replace("，", ", ").Replace("。", ". ").Replace("！", "! ")
        .Replace("：", ": ").Replace("；", "; ").Replace("？", "? ")
        .Replace("«", " “").Replace("»", "” ").Replace("《", " “").Replace("》", "” ")
        .Replace("（", " (").Replace("）", ") ");

    /// <summary> Converts arabic numbers to hanzi so they can be spoken in Chinese, e.g. "114" -> "一百一十四" (yet years digit-by-digit, "2024年" -> "二零二四年"). </summary>
    static string ConvertNumbers(string text) {
        text = YearNumber.Replace(text, m => $"{DigitsToHanzi(m.Groups[1].Value)}年");
        return Number.Replace(text, m => m.Groups[2].Success ? $"{IntegerToHanzi(m.Groups[1].Value)}点{DigitsToHanzi(m.Groups[2].Value[1..])}" : IntegerToHanzi(m.Groups[1].Value));
    }

    internal static string DigitsToHanzi(string digits) => string.Concat(digits.Select(d => "零一二三四五六七八九"[d - '0']));

    internal static string IntegerToHanzi(string digits) {
        if (digits.Length > 16) { return DigitsToHanzi(digits); }
        if (digits.TrimStart('0').Length == 0) { return "零"; }

        // Chinese groups digits per 4 (万/亿), with 十/百/千 within each group, and collapses zero-runs into a single 零.
        var sb = new StringBuilder();
        var groupNames = new[] { "", "万", "亿", "万亿" };
        for (int g = (digits.Length - 1) / 4; g >= 0; g--) {
            var group = digits[Math.Max(0, digits.Length - g * 4 - 4)..(digits.Length - g * 4)];
            if (group.TrimStart('0').Length == 0) { continue; }
            if (sb.Length > 0 && (group.Length < 4 || group[0] == '0')) { sb.Append('零'); }
            var unitNames = new[] { "", "十", "百", "千" };
            for (int i = 0; i < group.Length; i++) {
                if (group[i] == '0') { if (sb.Length > 0 && sb[^1] != '零' && group[i..].TrimStart('0').Length > 0) { sb.Append('零'); } continue; }
                sb.Append("零一二三四五六七八九"[group[i] - '0']).Append(unitNames[group.Length - 1 - i]);
            }
            sb.Append(groupNames[g]);
        }
        var result = sb.ToString().TrimEnd('零');
        return result.StartsWith("一十") ? result[1..] : result;
    }

    #endregion

    /// <summary> Whether the table gives the hanzi a reading of its own, so it is never passed over silently. </summary>
    internal static bool Knows(char hanzi) => legacy.Value.hanziToPinyin.ContainsKey(hanzi.ToString());

    internal static bool IsHanzi(char c) => c >= '一' && c <= '鿿';

    static readonly Regex YearNumber = new(@"(\d+)年", RegexOptions.Compiled);
    static readonly Regex Number = new(@"(\d+)(\.\d+)?", RegexOptions.Compiled);
    static readonly Regex WordSpaceBeforePunctuation = new(@" +([,.!?;:”)])", RegexOptions.Compiled);
    static readonly Regex MultiSpace = new(@" {2,}", RegexOptions.Compiled);
}
