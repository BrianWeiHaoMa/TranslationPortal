using System.Diagnostics;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using Xunit.Abstractions;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The one separate check of the real local engine on the CPU (R8): over short utterances covering English, Japanese,
/// Mandarin Chinese and Spanish, each as a source and as a target, each spoken by the engine's own voice, recognition, translation and voicing each return output in the
/// expected language, for each built-in model set whose files are present, the voice judged by recognizing it back, and the text is printed to be read for sense with the
/// time each step took. It asserts no words and no delay; a language is told by its script, and Spanish from English by its
/// own letters and commonest words. Run by its own command (<see cref="RealModelsFactAttribute"/>); the root <c>dotnet test</c> skips it.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class RealEngineCheck(ITestOutputHelper output)
{
    [RealModelsFact]
    public async Task Each_step_returns_output_in_the_expected_language_over_short_utterances_in_each_local_language()
    {
        // Each built-in model set whose files are all present is checked; a folder holding none checks nothing and fails.
        var ready = LocalModelPresets.All
            .Where(set =>
            {
                using var models = LocalModels.Open(RealModelsFactAttribute.DataFolder!, set.Manifest, send: null);
                return models.State.IsReady;
            })
            .ToList();
        Assert.NotEmpty(ready);
        foreach (var set in ready)
        {
            Print($"model set: {set.Name}");
            using var models = LocalModels.Open(RealModelsFactAttribute.DataFolder!, set.Manifest, send: null);
            var engine = new LocalEngine(models, RealLocalEngine.HostPath, EngineHostContainment.Contain);
            // R8's separate check runs on the CPU, even on a PC whose card could serve.
            engine.SetProcessing(LocalProcessing.ProcessorOnly);
            try
            {
                await Run(engine);
            }
            finally
            {
                engine.Shutdown();
            }
        }
    }

    private async Task Run(LocalEngine engine)
    {
        var clock = Stopwatch.StartNew();
        Assert.Null(await engine.Prepare(CancellationToken.None));
        Print($"prepare: {clock.Elapsed.TotalSeconds:F1} s");

        (Language From, string Said, Language To)[] utterances =
        [
            (Language.English, "Two enemies on the right, watch out.", Language.MandarinChinese),
            (Language.Japanese, "右に敵が二人いる、気をつけて。", Language.English),
            (Language.MandarinChinese, "我们去左边的房子吧。", Language.Japanese),
            (Language.Spanish, "Hay dos enemigos a la derecha, cuidado.", Language.English),
            (Language.Japanese, "左の建物に入った。", Language.Spanish),
        ];
        foreach (var (from, said, to) in utterances)
        {
            var spoken = await Step(engine.Synthesize(said, from, engine.DefaultVoice(from), CancellationToken.None), $"{from} voiced \"{said}\"");
            var heard = await Step(
                engine.Recognize(Resampler.ConvertWhole(spoken.Samples, spoken.SampleRate, 16_000), from, CancellationToken.None), $"{from} recognized");
            Print($"  \"{heard}\"");
            Assert.True(IsIn(heard, from), $"Recognition gave text that is not {from}.");
            var translated = await Step(engine.Translate(heard, from, to, "", [], CancellationToken.None), $"{from} to {to} translated");
            Print($"  \"{translated}\"");
            Assert.True(IsIn(translated, to), $"Translation gave text that is not {to}.");
            var voiced = await Step(engine.Synthesize(translated, to, engine.DefaultVoice(to), CancellationToken.None), $"{to} voiced");
            Print($"  {voiced.Samples.Length / (double)voiced.SampleRate:F1} s of sound at {voiced.SampleRate} Hz");
            Assert.Equal(24_000, voiced.SampleRate);
            // The voice is in the expected language when recognition gives it back as that language's text.
            var heardBack = await Step(
                engine.Recognize(Resampler.ConvertWhole(voiced.Samples, voiced.SampleRate, 16_000), to, CancellationToken.None), $"{to} voice recognized back");
            Print($"  \"{heardBack}\"");
            Assert.True(IsIn(heardBack, to), $"The voiced translation is not heard as {to}.");
        }

        // Kokoro is given the speed factor (S11): the slowest stop speaks the same words for longer than the fastest.
        const string Paced = "Two enemies on the right, watch out.";
        var slow = await Step(engine.Synthesize(Paced, Language.English, engine.DefaultVoice(Language.English), CancellationToken.None, speed: VoiceSpeed.Slowest), "voiced at 0.8x");
        var fast = await Step(engine.Synthesize(Paced, Language.English, engine.DefaultVoice(Language.English), CancellationToken.None, speed: VoiceSpeed.Fastest), "voiced at 1.3x");
        Print($"  {slow.Samples.Length / (double)slow.SampleRate:F1} s at 0.8x, {fast.Samples.Length / (double)fast.SampleRate:F1} s at 1.3x");
        Assert.True(slow.Samples.Length > fast.Samples.Length * 1.3, "The slowest speed does not speak for longer than the fastest.");
    }

    // Read without models: Spanish and English share a script, so letters alone would pass English given for Spanish.
    [Theory]
    [InlineData("Hay dos enemigos a la derecha, cuidado.", Language.Spanish)]
    [InlineData("¿Dónde está?", Language.Spanish)]
    [InlineData("Entró en el edificio de la izquierda.", Language.Spanish)]
    [InlineData("There are two enemies on the right, watch out.", Language.English)]
    [InlineData("She went into the building on the left.", Language.English)]
    [InlineData("右に敵が二人いる。", Language.Japanese)]
    [InlineData("我们去左边的房子吧。", Language.MandarinChinese)]
    public void Each_language_is_told_apart_from_the_others(string text, Language language) =>
        Assert.All(new[] { Language.English, Language.Japanese, Language.MandarinChinese, Language.Spanish },
            other => Assert.Equal(other == language, IsIn(text, other)));

    // Japanese is told apart by its kana, Mandarin by hanzi without kana, Spanish and English by Latin letters, Spanish by
    // its own letters and marks or more of its commonest words than of English's.
    private static bool IsIn(string text, Language language) => language switch
    {
        Language.Japanese => text.Any(symbol => symbol is >= '぀' and <= 'ヿ'),
        Language.MandarinChinese => text.Any(symbol => symbol is >= '一' and <= '鿿') && !text.Any(symbol => symbol is >= '぀' and <= 'ヿ'),
        Language.Spanish => IsLatin(text) && IsSpanish(text),
        _ => IsLatin(text) && !IsSpanish(text),
    };

    private static bool IsLatin(string text) => text.Any(char.IsAsciiLetter) && !text.Any(symbol => symbol is >= '぀' and <= '鿿');

    private static bool IsSpanish(string text)
    {
        string[] spanish = ["el", "la", "los", "las", "de", "del", "que", "y", "en", "un", "una", "es", "hay", "por", "con", "para", "se", "al", "lo", "su"];
        string[] english = ["the", "is", "are", "to", "of", "and", "on", "in", "you", "it", "we", "there", "they", "she", "he", "out", "into", "at", "let's"];
        var words = text.ToLowerInvariant().Split([' ', ',', '.', '!', '?', '¿', '¡', ';', ':'], StringSplitOptions.RemoveEmptyEntries);
        return text.Any("áéíóúñüÁÉÍÓÚÑÜ¿¡".Contains) || words.Count(spanish.Contains) > words.Count(english.Contains);
    }

    private async Task<T> Step<T>(Task<StepResult<T>> step, string what)
    {
        var clock = Stopwatch.StartNew();
        var result = await step;
        Print($"{what}: {(result.Failure is { } failure ? $"failed {failure.Cause}: {failure.Sentence}" : "done")} ({clock.Elapsed.TotalSeconds:F1} s)");
        Assert.Null(result.Failure);
        return result.Value!;
    }

    // Shown by the test runner and kept beside its other output, so the text can be read for sense.
    private void Print(string line)
    {
        output.WriteLine(line);
        Console.WriteLine(line);
    }
}
