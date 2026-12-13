namespace TranslationPortal.EngineHost;

/// <summary>
/// The voice model's four front ends, one per language the local engine offers (P3), each turning text into the
/// phonemes Kokoro speaks (S11); loaded together, so no step waits on them.
/// </summary>
public sealed class FrontEnds
{
    private readonly EnglishFrontEnd english;
    private readonly JapaneseFrontEnd japanese;
    private readonly MandarinFrontEnd mandarin;
    private readonly SpanishFrontEnd spanish;

    private FrontEnds(EnglishFrontEnd english)
    {
        this.english = english;
        japanese = JapaneseFrontEnd.Load(english);
        mandarin = MandarinFrontEnd.Load(english);
        spanish = SpanishFrontEnd.Load();
    }

    public static FrontEnds Load() => new(EnglishFrontEnd.Load());

    /// <summary>
    /// <paramref name="text"/> as the phonemes <paramref name="voice"/> speaks in <paramref name="language"/> (a stored
    /// language name), with the marks that are not sounds left as <see cref="KokoroPhonemes.WithoutSilentMarks"/> says;
    /// null when that language has no front end here, the voice is not one of its own, or a word of the text cannot be said.
    /// </summary>
    public string? Phonemes(string text, string language, string voice)
    {
        var phonemes = language switch
        {
            "en" => english.Phonemes(text, voice),
            "ja" => japanese.Phonemes(text, voice),
            "zh" => mandarin.Phonemes(text, voice),
            "es" => spanish.Phonemes(text, voice),
            _ => null,
        };
        return phonemes is null ? null : KokoroPhonemes.WithoutSilentMarks(phonemes);
    }

    /// <summary>
    /// Whether <paramref name="text"/> can be said in <paramref name="language"/>: its front end says every word, and every
    /// symbol it gives is in the voice model's alphabet with something to speak, as synthesis requires, so local
    /// <c>translate</c> returns only text its own <c>synthesize</c> speaks (Composition Engines). Kokoro's voices are named
    /// by their language's letter, which picks the front end; an English one reads American English here.
    /// </summary>
    public bool CanSay(string text, string language)
    {
        if (Phonemes(text, language, language switch { "en" => "a", "ja" => "j", "es" => "e", _ => "z" }) is not { } phonemes)
        {
            return false;
        }

        try
        {
            return KokoroPhonemes.Passes(phonemes).Count > 0;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
