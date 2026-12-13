using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.EngineHost;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// A voice sample's sentence is text the local voice speaks as plain words (Composition Engines, T5). The English front
/// end accepts a word its lexicon lacks by spelling it letter by letter, so for English its own check proves nothing:
/// every word must be in the lexicons the engine host ships.
/// </summary>
public sealed partial class VoiceSampleSentenceTests
{
    private static readonly FrontEnds FrontEnds = FrontEnds.Load();

    [Theory]
    [InlineData("us")]
    [InlineData("gb")]
    public void Every_word_of_the_English_sentence_is_in_the_shipped_lexicon(string dialect)
    {
        var lexicon = Lexicon(dialect);
        var words = Word().Matches(DirectionsPart.SampleSentence(Language.English)).Select(word => word.Value).ToList();

        Assert.NotEmpty(words);
        Assert.All(words, word => Assert.True(lexicon.Contains(word) || lexicon.Contains(word.ToLowerInvariant()), $"\"{word}\" would be spelled."));
    }

    [Theory]
    [InlineData(Language.English)]
    [InlineData(Language.Japanese)]
    [InlineData(Language.MandarinChinese)]
    [InlineData(Language.Spanish)]
    public void Each_sentence_passes_its_languages_front_end(Language language) =>
        Assert.True(FrontEnds.CanSay(DirectionsPart.SampleSentence(language), language.Name()));

    [Theory]
    [InlineData(Language.Korean, @"^[\uAC00-\uD7A3 ,.]+$")]
    [InlineData(Language.Spanish, @"\bhablo\b")]
    [InlineData(Language.BrazilianPortuguese, @"\bvocê\b")]
    [InlineData(Language.French, @"\bvoix\b")]
    [InlineData(Language.German, @"\bspreche\b")]
    [InlineData(Language.Russian, @"^[\u0400-\u04FF ,.]+$")]
    [InlineData(Language.Italian, @"\bparlo\b")]
    [InlineData(Language.Polish, @"\bmówię\b")]
    [InlineData(Language.Turkish, @"\bsesim\b")]
    [InlineData(Language.Vietnamese, @"\bgiọng\b")]
    [InlineData(Language.Indonesian, @"\bberbicara\b")]
    [InlineData(Language.Dutch, @"\bspreek\b")]
    [InlineData(Language.Hindi, @"^[\u0900-\u097F ,]+$")]
    [InlineData(Language.Cantonese, @"^[\u4E00-\u9FFF，。]+$")]
    [InlineData(Language.Filipino, @"\bnagsasalita\b")]
    public void A_language_beyond_the_first_three_has_its_own_sentence_in_plain_words(Language language, string ownWords)
    {
        var sentence = DirectionsPart.SampleSentence(language);

        Assert.Matches(ownWords, sentence);
        // Plain words: letters and ordinary punctuation (Cantonese's full-width comma and stop, Hindi's stop), nothing a
        // voice model reads as a control (Composition Engines).
        var punctuation = language switch { Language.Cantonese => "，。", Language.Hindi => " ,।", _ => " ,.'" };
        Assert.Matches(@"^[\p{L}\p{M}" + punctuation + "]+$", sentence);
        Assert.All(Enum.GetValues<Language>().Where(other => other != language), other => Assert.NotEqual(DirectionsPart.SampleSentence(other), sentence));
    }

    [Fact]
    public void Every_language_has_a_sample_sentence_with_words()
    {
        Assert.All(Enum.GetValues<Language>(), language =>
            Assert.Contains(DirectionsPart.SampleSentence(language).EnumerateRunes(), Rune.IsLetter));
    }

    // The gold section's words, as the host's English front end reads them from its embedded lexicon.
    private static HashSet<string> Lexicon(string dialect)
    {
        using var stream = typeof(FrontEnds).Assembly.GetManifestResourceStream($"MisakiSharp.en_lexicon_{dialect}_gold.tsv.gz")!;
        using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress), Encoding.UTF8);
        var words = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0 && line[0] != '#')
            {
                words.Add(line.Split('\t')[0]);
            }
        }

        return words;
    }

    [GeneratedRegex(@"[A-Za-z']+")]
    private static partial Regex Word();
}
