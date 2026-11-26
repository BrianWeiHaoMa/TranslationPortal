// Copied from MisakiSharp (https://github.com/Lyrcaxis/MisakiSharp) at commit beb91a9, Apache-2.0; see
// MisakiSharp.LICENSE.txt and MisakiSharp.NOTICE.txt beside it. Changed by TranslationPortal: the SILVER sections and the number
// verbalization (from num2words) are removed; numbers reach it already in words (SpokenNumbers.cs). Nothing else is
// changed but the comments that named them.
#nullable disable
namespace MisakiSharp;

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

public sealed partial class EnglishG2P {
    /// <summary> Dictionary-based word-to-phonemes resolver -- gold entries are curated (rating 4), spellouts get 3, unknowns null. </summary>
    /// <remarks> Entries are either a plain phoneme string or a per-POS-tag table with a DEFAULT. Ratings ride along every result so callers can judge confidence. </remarks>
    public sealed partial class Lexicon {
        readonly bool british;
        readonly Dictionary<string, object> golds;
        readonly (double Some, double All) capStresses = (0.5, 2);

        const string UsTaus = "AIOWYiuæɑəɛɪɹʊʌ";
        static readonly Dictionary<string, string> AddSymbols = new() { ["."] = "dot", ["/"] = "slash" };
        static readonly Dictionary<string, string> Symbols = new() { ["%"] = "percent", ["&"] = "and", ["+"] = "plus", ["@"] = "at" };

        public Lexicon(bool british) {
            this.british = british;
            golds = Load($"en_lexicon_{(british ? "gb" : "us")}_gold.tsv.gz");
        }

        /// <summary> Reads the embedded pre-grown lexicon: '##SECTION' markers, then `word\tps` or `word\tTAG=ps\tTAG=ps...` lines ('TAG=' empty means null). </summary>
        static Dictionary<string, object> Load(string name) {
            var sections = new Dictionary<string, Dictionary<string, object>>();
            Dictionary<string, object> current = null;
            using var stream = typeof(EnglishG2P).Assembly.GetManifestResourceStream($"MisakiSharp.{name}");
            using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress), Encoding.UTF8);
            while (reader.ReadLine() is string line) {
                if (line.StartsWith("##")) { current = sections[line[2..]] = []; continue; }
                if (line.Length == 0 || line[0] == '#') { continue; }
                var fields = line.Split('\t');
                current[fields[0]] = fields.Length == 2 && !fields[1].Contains('=') ? fields[1]
                    : fields.Skip(1).Select(c => c.Split('=', 2)).ToDictionary(t => t[0], t => t[1].Length > 0 ? t[1] : null);
            }
            return sections["GOLD"];
        }

        /// <summary> Registers custom pronunciations as gold entries, so they win over spelling. </summary>
        /// <remarks> Grows capitalization variants like misaki's grow_dictionary ("kokoro" also covers "Kokoro"), with explicitly listed words winning over grown ones. </remarks>
        public void AddWords(List<(string word, string phonemes)> dict) {
            foreach (var (word, ps) in dict) { if (GrowVariant(word) is string variant) { golds[variant] = ps; } }
            foreach (var (word, ps) in dict) { golds[word] = ps; }
        }

        /// <summary> The capitalization variant misaki's grow_dictionary would add ("word" == "Word"), or null when there's none. </summary>
        static string GrowVariant(string word) {
            if (word.Length < 2) { return null; }
            var (lower, capitalized) = (word.ToLower(), char.ToUpper(word[0]) + word[1..].ToLower());
            return word == lower ? (word != capitalized ? capitalized : null) : (word == capitalized ? lower : null);
        }

        /// <summary> Resolves one token to (phonemes, rating), or (null, null) when the word is out of reach -- the caller decides on fallback. </summary>
        public (string Ps, int? Rating) Phonemize(MToken tk, TokenContext ctx) {
            var word = (tk.Alias ?? tk.Text).Replace('‘', '\'').Replace('’', '\'');
            word = string.Concat(word.Normalize(NormalizationForm.FormKC).Select(NumericIfNeeded));
            double? stress = word == word.ToLowerInvariant() ? null : (word == word.ToUpperInvariant() ? capStresses.All : capStresses.Some);
            var (ps, rating) = GetWord(word, tk.Tag, stress, ctx);
            if (ps is not null) { return (ApplyStress(AppendCurrency(ps, tk.Currency), tk.Stress), rating); }
            return (null, null);
        }

        (string, int?) GetWord(string word, string tag, double? stress, TokenContext ctx) {
            var (ps, rating) = GetSpecialCase(word, tag, stress, ctx);
            if (ps is not null) { return (ps, rating); }
            var wl = word.ToLowerInvariant();
            if (word.Length > 1 && IsAlpha(word.Replace("'", "")) && word != wl && (tag != "NNP" || word.Length > 7)
                && !golds.ContainsKey(word) && (word == word.ToUpperInvariant() || word[1..] == word[1..].ToLowerInvariant())
                && (golds.ContainsKey(wl) || StemS(wl, tag, stress, ctx).Item1 is { Length: > 0 }
                    || StemEd(wl, tag, stress, ctx).Item1 is { Length: > 0 } || StemIng(wl, tag, stress, ctx).Item1 is { Length: > 0 })) {
                word = wl;
            }
            if (IsKnown(word, tag)) { return Lookup(word, tag, stress, ctx); }
            if (word.EndsWith("s'") && IsKnown(word[..^2] + "'s", tag)) { return Lookup(word[..^2] + "'s", tag, stress, ctx); }
            if (word.EndsWith('\'') && IsKnown(word[..^1], tag)) { return Lookup(word[..^1], tag, stress, ctx); }
            var stemmed = StemS(word, tag, stress, ctx);
            if (stemmed.Item1 is null) { stemmed = StemEd(word, tag, stress, ctx); }
            if (stemmed.Item1 is null) { stemmed = StemIng(word, tag, stress ?? 0.5, ctx); }
            return stemmed;
        }

        (string, int?) GetSpecialCase(string word, string tag, double? stress, TokenContext ctx) {
            if (tag == "ADD" && AddSymbols.TryGetValue(word, out var addSymbol)) { return Lookup(addSymbol, null, -0.5, ctx); }
            if (Symbols.TryGetValue(word, out var symbol)) { return Lookup(symbol, null, null, ctx); }
            if (word.Trim('.').Contains('.') && IsAlpha(word.Replace(".", "")) && word.Split('.').Max(s => s.Length) < 3) { return GetNNP(word); }
            if (word is "a" or "A") { return (tag == "DT" ? "ɐ" : "ˈA", 4); }
            if (word is "am" or "Am" or "AM") {
                if (tag.StartsWith("NN")) { return GetNNP(word); }
                if (ctx.FutureVowel is null || word != "am" || stress > 0) { return ((string)golds["am"], 4); }
                return ("ɐm", 4);
            }
            if (word is "an" or "An" or "AN") { return word == "AN" && tag.StartsWith("NN") ? GetNNP(word) : ("ɐn", 4); }
            if (word == "I" && tag == "PRP") { return ($"{SecondaryStress}I", 4); }
            if (word is "by" or "By" or "BY" && GetParentTag(tag) == "ADV") { return ("bˈI", 4); }
            if (word is "to" or "To" || (word == "TO" && tag is "TO" or "IN")) {
                return (ctx.FutureVowel switch { null => (string)golds["to"], false => "tə", true => "tʊ" }, 4);
            }
            if (word is "in" or "In" || (word == "IN" && tag != "NNP")) {
                return ((ctx.FutureVowel is null || tag != "IN" ? $"{PrimaryStress}" : "") + "ɪn", 4);
            }
            if (word is "the" or "The" || (word == "THE" && tag == "DT")) { return (ctx.FutureVowel == true ? "ði" : "ðə", 4); }
            if (tag == "IN" && VsRegex.IsMatch(word)) { return Lookup("versus", null, null, ctx); }
            if (word is "used" or "Used" or "USED") {
                var used = (Dictionary<string, string>)golds["used"];
                return (tag is "VBD" or "JJ" && ctx.FutureTo ? used["VBD"] : used["DEFAULT"], 4);
            }
            return (null, null);
        }

        static string GetParentTag(string tag) => tag switch {
            null => null,
            _ when tag.StartsWith("VB") => "VERB",
            _ when tag.StartsWith("NN") => "NOUN",
            _ when tag.StartsWith("ADV") || tag.StartsWith("RB") => "ADV",
            _ when tag.StartsWith("ADJ") || tag.StartsWith("JJ") => "ADJ",
            _ => tag,
        };

        /// <summary> Spells the word out letter-by-letter (acronym style), softening every stress except the last, which turns primary. </summary>
        (string, int?) GetNNP(string word) {
            var letters = word.Where(char.IsLetter).Select(c => golds.GetValueOrDefault($"{char.ToUpperInvariant(c)}") as string).ToList();
            if (letters.Any(p => p is null)) { return (null, null); }
            var ps = ApplyStress(string.Concat(letters), 0);
            int last = ps.LastIndexOf(SecondaryStress);
            return (last < 0 ? ps : $"{ps[..last]}{PrimaryStress}{ps[(last + 1)..]}", 3);
        }

        bool IsKnown(string word, string tag) {
            if (golds.ContainsKey(word) || Symbols.ContainsKey(word)) { return true; }
            if (!IsAlpha(word) || !word.All(c => c is '\'' or '-' or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z'))) { return false; }
            if (word.Length == 1) { return true; }
            if (word == word.ToUpperInvariant() && golds.ContainsKey(word.ToLowerInvariant())) { return true; }
            return word[1..] == word[1..].ToUpperInvariant();
        }

        (string, int?) Lookup(string word, string tag, double? stress, TokenContext ctx) {
            bool isNNP = false;
            if (word == word.ToUpperInvariant() && !golds.ContainsKey(word)) {
                word = word.ToLowerInvariant(); // known words ("NOT", "REALLY") read as the word
                isNNP = tag == "NNP" && !golds.ContainsKey(word);
            }
            var (entry, rating) = (golds.GetValueOrDefault(word), (int?)4);
            var ps = entry as string;
            if (entry is Dictionary<string, string> tagged) {
                if (ctx is { FutureVowel: null } && tagged.ContainsKey("None")) { tag = "None"; }
                else if (tag is null || !tagged.ContainsKey(tag)) { tag = GetParentTag(tag); }
                ps = tag is not null && tagged.TryGetValue(tag, out var byTag) ? byTag : tagged["DEFAULT"];
            }
            if (ps is null || (isNNP && !ps.Contains(PrimaryStress))) {
                var nnp = GetNNP(word);
                if (nnp.Item1 is not null) { return nnp; }
            }
            return (ApplyStress(ps, stress), rating);
        }

        string AppendS(string stem) {
            if (string.IsNullOrEmpty(stem)) { return null; }
            if ("ptkfθ".Contains(stem[^1])) { return stem + "s"; }
            if ("szʃʒʧʤ".Contains(stem[^1])) { return stem + (british ? "ɪz" : "ᵻz"); }
            return stem + "z";
        }

        string AppendEd(string stem) {
            if (string.IsNullOrEmpty(stem)) { return null; }
            if ("pkfθʃsʧ".Contains(stem[^1])) { return stem + "t"; }
            if (stem[^1] == 'd') { return stem + (british ? "ɪd" : "ᵻd"); }
            if (stem[^1] != 't') { return stem + "d"; }
            if (british || stem.Length < 2) { return stem + "ɪd"; }
            if (UsTaus.Contains(stem[^2])) { return stem[..^1] + "ɾᵻd"; }
            return stem + "ᵻd";
        }

        string AppendIng(string stem) {
            if (string.IsNullOrEmpty(stem)) { return null; }
            if (british && "əː".Contains(stem[^1])) { return null; }
            if (!british && stem.Length > 1 && stem[^1] == 't' && UsTaus.Contains(stem[^2])) { return stem[..^1] + "ɾɪŋ"; }
            return stem + "ɪŋ";
        }

        (string, int?) StemS(string word, string tag, double? stress, TokenContext ctx) {
            string stem = null;
            if (word.Length < 3 || !word.EndsWith('s')) { return (null, null); }
            if (!word.EndsWith("ss") && IsKnown(word[..^1], tag)) { stem = word[..^1]; }
            else if ((word.EndsWith("'s") || (word.Length > 4 && word.EndsWith("es") && !word.EndsWith("ies"))) && IsKnown(word[..^2], tag)) { stem = word[..^2]; }
            else if (word.Length > 4 && word.EndsWith("ies") && IsKnown(word[..^3] + "y", tag)) { stem = word[..^3] + "y"; }
            else { return (null, null); }
            var (ps, rating) = Lookup(stem, tag, stress, ctx);
            return (AppendS(ps), rating);
        }

        (string, int?) StemEd(string word, string tag, double? stress, TokenContext ctx) {
            string stem = null;
            if (word.Length < 4 || !word.EndsWith('d')) { return (null, null); }
            if (!word.EndsWith("dd") && IsKnown(word[..^1], tag)) { stem = word[..^1]; }
            else if (word.Length > 4 && word.EndsWith("ed") && !word.EndsWith("eed") && IsKnown(word[..^2], tag)) { stem = word[..^2]; }
            else { return (null, null); }
            var (ps, rating) = Lookup(stem, tag, stress, ctx);
            return (AppendEd(ps), rating);
        }

        (string, int?) StemIng(string word, string tag, double? stress, TokenContext ctx) {
            string stem = null;
            if (word.Length < 5 || !word.EndsWith("ing")) { return (null, null); }
            if (word.Length > 5 && IsKnown(word[..^3], tag)) { stem = word[..^3]; }
            else if (IsKnown(word[..^3] + "e", tag)) { stem = word[..^3] + "e"; }
            else if (word.Length > 5 && DoubledIngRegex.IsMatch(word) && IsKnown(word[..^4], tag)) { stem = word[..^4]; }
            else { return (null, null); }
            var (ps, rating) = Lookup(stem, tag, stress, ctx);
            return (AppendIng(ps), rating);
        }

        string AppendCurrency(string ps, string currency) {
            if (string.IsNullOrEmpty(currency) || !Currencies.TryGetValue(currency, out var units)) { return ps; }
            var (plural, _) = StemS(units.Unit + "s", null, null, null);
            return string.IsNullOrEmpty(plural) ? ps : $"{ps} {plural}";
        }

        internal static bool IsDigits(string text) => text.Length > 0 && text.All(c => c is >= '0' and <= '9');
        static bool IsAlpha(string text) => text.Length > 0 && text.All(char.IsLetter);
        static char NumericIfNeeded(char c) => char.IsDigit(c) && char.GetNumericValue(c) is var n && n == (int)n ? (char)('0' + (int)n) : c;

        static readonly Regex VsRegex = new(@"^vs\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        static readonly Regex DoubledIngRegex = new(@"([bcdgklmnprstvxz])\1ing$|cking$", RegexOptions.Compiled);
    }
}
