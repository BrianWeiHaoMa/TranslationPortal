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
    public void Each_sentence_passes_its_languages_front_end(Language language) =>
        Assert.True(FrontEnds.CanSay(DirectionsPart.SampleSentence(language), language.Name()));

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
