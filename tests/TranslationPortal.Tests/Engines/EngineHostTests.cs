using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.EngineHost;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>The real engine host process over whisper.cpp's model-format file for tests (Composition Engines, R6, R8).</summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task A_loaded_host_answers_silence_as_no_speech_in_the_language_it_is_told()
    {
        using var host = new RealEngineHost();

        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);
        var heard = await host.Answer(host.Send(EngineHostWire.Recognize, language: "ja", samples: new float[16_000]), Generous);

        Assert.Null(loaded.Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, heard.Cause);
        Assert.Null(heard.Text);
    }

    [Fact]
    public async Task A_file_that_is_not_a_model_fails_the_load_and_the_steps_after_it()
    {
        using var folder = new ScratchFolder();
        var notAModel = folder.File("ggml-large-v3-turbo-q5_0.bin");
        await File.WriteAllBytesAsync(notAModel, Enumerable.Range(0, 4096).Select(i => (byte)(i * 31)).ToArray());
        using var host = new RealEngineHost();

        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: notAModel), Generous);
        var heard = await host.Answer(host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]), Generous);

        Assert.Equal(EngineHostWire.Causes.LoadFailed, loaded.Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, heard.Cause);
    }

    [Fact]
    public async Task A_language_other_than_the_four_is_refused_and_never_guessed()
    {
        using var host = new RealEngineHost();
        var loaded = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);

        var heard = await host.Answer(host.Send(EngineHostWire.Recognize, language: "auto", samples: new float[16_000]), Generous);
        var told = await host.Answer(host.Send(EngineHostWire.Recognize, language: "zh", samples: new float[16_000]), Generous);
        var spanish = await host.Answer(host.Send(EngineHostWire.Recognize, language: "es", samples: new float[16_000]), Generous);

        Assert.Null(loaded.Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, heard.Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, told.Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, spanish.Cause);
    }

    [Fact]
    public async Task An_abandoned_recognition_stops_and_the_next_one_is_answered()
    {
        using var host = new RealEngineHost();
        await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);
        // About 20 windows of 30 s, each about 2 s of computing here: some 40 s unless the abandon stops it.
        var noise = new float[16_000 * 600];
        var random = new Random(7);
        for (var i = 0; i < noise.Length; i++)
        {
            noise[i] = (float)(random.NextDouble() - 0.5) * 0.2f;
        }

        var held = host.Send(EngineHostWire.Recognize, language: "en", samples: noise);
        var waiting = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        var next = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        host.Abandon(waiting);
        host.Abandon(held);

        // A host that only discarded the answer would end the held step with its result, not as abandoned, and one
        // that let the model finish first would answer only after every window.
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(held, TimeSpan.FromSeconds(20))).Cause);
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(waiting, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, (await host.Answer(next, Generous)).Cause);
    }

    [Fact]
    public async Task Abandoning_a_queued_step_while_an_earlier_step_runs_answers_abandoned_once_immediately_and_never_again_on_drain()
    {
        using var host = new RealEngineHost();
        await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);
        var idle = RealLocalEngine.ComputedBy(host.ProcessId);

        // Two 30 s windows keep the host busy past the caller's 1 s abandon grace while still finishing on its own.
        var held = host.Send(EngineHostWire.Recognize, language: "en", samples: RealLocalEngine.Noise(60));
        RealLocalEngine.WaitUntilComputing(host.ProcessId, idle);

        var queuedAbandoned = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        var queuedAfter = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        host.Abandon(queuedAbandoned);
        // Duplicate and unknown abandons must emit nothing.
        host.Abandon(queuedAbandoned);
        host.Abandon(999_999);

        var abandonedAnswer = await host.Answer(queuedAbandoned, Generous);
        Assert.Equal(EngineHostWire.Causes.Abandoned, abandonedAnswer.Cause);
        Assert.False(host.HasAnswered(held), "The queued abandon waited for the running step to finish.");

        var heldAnswer = await host.Answer(held, Generous);
        var afterAnswer = await host.Answer(queuedAfter, Generous);
        Assert.NotEqual(EngineHostWire.Causes.Abandoned, heldAnswer.Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, afterAnswer.Cause);

        // Observe every raw stdout answer line so a duplicate answer on queue drain cannot be masked by TrySetResult.
        var received = host.ReceivedAnswers;
        var abandonedEntries = received.Select((answer, index) => (answer, index)).Where(entry => entry.answer.Id == queuedAbandoned).ToList();
        var heldEntries = received.Select((answer, index) => (answer, index)).Where(entry => entry.answer.Id == held).ToList();
        var afterEntries = received.Select((answer, index) => (answer, index)).Where(entry => entry.answer.Id == queuedAfter).ToList();
        Assert.Single(abandonedEntries);
        Assert.Single(heldEntries);
        Assert.Single(afterEntries);
        Assert.True(abandonedEntries[0].index < heldEntries[0].index, "Queued abandon must be emitted before the running step finishes.");
        Assert.True(heldEntries[0].index < afterEntries[0].index, "Queued step after the abandoned one must still run in order.");
        Assert.DoesNotContain(received, answer => answer.Id == 999_999);
    }

    [Fact]
    public void Sound_that_never_rises_above_silence_is_no_speech_and_any_louder_sample_is_heard()
    {
        var quiet = RealLocalEngine.Noise(2).Select(sample => sample / 200).ToArray();
        var heard = (float[])quiet.Clone();
        heard[16_000] = 0.002f;

        Assert.True(RecognizedText.IsSilent(new float[32_000]));
        Assert.True(RecognizedText.IsSilent(quiet));
        Assert.False(RecognizedText.IsSilent(heard));
        Assert.False(RecognizedText.IsSilent([0f, float.NaN]));
    }

    [Theory]
    [InlineData(new[] { " Two enemies on the right." }, "Two enemies on the right.")]
    [InlineData(new[] { " [BLANK_AUDIO]" }, null)]
    [InlineData(new[] { " (silence)", "  " }, null)]
    [InlineData(new[] { " [Music]", " *sigh*" }, null)]
    [InlineData(new[] { "", " ..." }, null)]
    [InlineData(new[] { "（咳嗽）", "【音楽】" }, null)]
    [InlineData(new[] { "𠮷" }, "𠮷")]
    [InlineData(new[] { " 右に敵が二人いる", " [BLANK_AUDIO]", " 気をつけて" }, "右に敵が二人いる 気をつけて")]
    public void Annotations_and_blanks_are_not_words(string[] segments, string? expected) =>
        Assert.Equal(expected, RecognizedText.From(segments));

    // Each form is one as the voice front end sees it after its normalization, in brackets the annotations do not drop.
    [Theory]
    [InlineData(new[] { " ［hello］﹙/kˈæt/﹚ there" }, "hello there")]
    [InlineData(new[] { " Call ［Captain］﹙M﹚ now" }, "Call Captain (M) now")]
    [InlineData(new[] { " ［right］﹙1﹚", " ［left］﹙﹚" }, "right left")]
    [InlineData(new[] { " ［﹙/x/﹚" }, "［﹙/x/﹚")]
    [InlineData(new[] { " 价格是¥100。" }, "价格是¥100。")]
    public void Recognized_words_hold_no_inline_form_the_voice_reads_as_a_control(string[] segments, string expected)
    {
        var words = RecognizedText.From(segments);

        Assert.Equal(expected, words);
        Assert.Equal(words, ReplyText.WithoutInlineForms(words!));
    }

    [Fact]
    public void Text_a_native_library_prints_beside_an_answer_is_ignored()
    {
        var line = EngineHostWire.Line(new EngineHostAnswer(4, Text: "words"));

        Assert.Null(EngineHostWire.ReadAnswer("whisper_init_from_file: loading model"));
        Assert.Equal(new EngineHostAnswer(4, Text: "words"), EngineHostWire.ReadAnswer("ggml: noise without a newline" + line));
    }

    [Fact]
    public void Only_the_host_references_whisper_and_llamasharp_and_it_names_no_network_or_file_writing_call()
    {
        var source = Path.Combine(RepositoryRoot.Path, "src");
        // The app copies the host's files into its folder but references neither package and compiles against no host code.
        var app = File.ReadAllText(Path.Combine(source, "TranslationPortal", "TranslationPortal.csproj"));
        Assert.DoesNotContain("<PackageReference Include=\"Whisper", app, StringComparison.Ordinal);
        Assert.DoesNotContain("<PackageReference Include=\"LLamaSharp", app, StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"LLamaSharp\" />",
            File.ReadAllText(Path.Combine(source, "TranslationPortal.EngineHost", "TranslationPortal.EngineHost.csproj")), StringComparison.Ordinal);
        Assert.Contains(
            "<ProjectReference Include=\"..\\TranslationPortal.EngineHost\\TranslationPortal.EngineHost.csproj\" ReferenceOutputAssembly=\"false\" Private=\"false\" />",
            app, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(app, "<ProjectReference "));
        var forbidden = new Regex(
            @"\b(HttpClient|HttpMessageHandler|WebRequest|WebClient|Socket|TcpClient|UdpClient|ClientWebSocket|Dns|" +
            @"File\.(Write|Append|Create|Open|Move|Copy|Replace)\w*|FileStream|StreamWriter\s*\(\s*""|Directory\.Create\w*)\b");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(source, "TranslationPortal.EngineHost"), "*.cs"))
        {
            var match = forbidden.Match(File.ReadAllText(file));
            Assert.False(match.Success, $"{Path.GetFileName(file)} names {match.Value}.");
        }
    }
}
