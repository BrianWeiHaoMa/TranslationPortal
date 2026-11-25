using System.Diagnostics;
using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class SpeechDetectorTests
{
    private static readonly Instant Origin = new(732421);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(201);

    [Fact]
    public void SilenceAndALoudToneStayIdle()
    {
        var tone = Enumerable.Range(0, 6144)
            .Select(index => (float)(0.366 * Math.Sin(2 * Math.PI * 2200 * index / CapturedBlock.SampleRate)))
            .ToArray();
        using var stream = new SpeechDetector(Pause, TimeSpan.FromSeconds(2));
        List<SpeechBoundary> boundaries = [];

        Feed(stream, new float[6144], 0, 319, boundaries);
        Feed(stream, tone, 6144, 319, boundaries);

        Assert.Empty(boundaries);
    }

    [Theory]
    [InlineData(160)]
    [InlineData(509)]
    [InlineData(50000)]
    public void OnsetArrivesDuringSpeechAndOnlyTheLongPauseEndsIt(int delivery)
    {
        var spoken = SpeechSamples.Vowels(12288);
        float[] audio = [.. new float[5120], .. spoken, .. new float[2048], .. spoken, .. new float[6144]];
        using var stream = new SpeechDetector(Pause, TimeSpan.FromSeconds(3));
        List<SpeechBoundary> boundaries = [];

        Feed(stream, audio[..9216], 0, delivery, boundaries);
        Assert.Equal(new SpeechStarted(At(5120)), Assert.Single(boundaries));

        Feed(stream, audio[9216..31744], 9216, delivery, boundaries);
        Assert.Single(boundaries);

        Feed(stream, audio[31744..], 31744, delivery, boundaries);
        var end = Assert.IsType<SpeechEnded>(Assert.Single(boundaries.Skip(1)));
        Assert.Equal(At(34960), end.At);
        Assert.Equal(audio[5120..34960], end.Samples);
    }

    [Theory]
    [InlineData(160)]
    [InlineData(509)]
    [InlineData(50000)]
    public void EveryMaximumContinuesAtTheSameInstantWithTheOriginalSamples(int delivery)
    {
        var spoken = SpeechSamples.Vowels(12288);
        float[] audio = [.. new float[5120], .. spoken];
        using var stream = new SpeechDetector(Pause, TimeSpan.FromMilliseconds(191));
        List<SpeechBoundary> boundaries = [];

        Feed(stream, audio, 0, delivery, boundaries);

        Assert.Equal(9, boundaries.Count);
        var cuts = new[] { 5120, 8176, 11232, 14288, 17344 };
        for (var index = 0; index < cuts.Length; index++)
        {
            Assert.Equal(new SpeechStarted(At(cuts[index])), boundaries[2 * index]);
            if (index > 0)
            {
                var end = Assert.IsType<SpeechEnded>(boundaries[2 * index - 1]);
                Assert.Equal(At(cuts[index]), end.At);
                Assert.Equal(audio[cuts[index - 1]..cuts[index]], end.Samples);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppingInAnEndObserverDiscardsTheRestOfTheDelivery(bool resetInObserver)
    {
        var spoken = SpeechSamples.Vowels(12288);
        using var stream = new SpeechDetector(Pause, TimeSpan.FromMilliseconds(191));
        List<SpeechBoundary> boundaries = [];

        Assert.Null(stream.Take(new CapturedBlock(spoken, Origin), boundary =>
        {
            boundaries.Add(boundary);
            if (boundary is SpeechStarted)
            {
                return true;
            }

            if (resetInObserver)
            {
                stream.Reset();
            }

            return resetInObserver;
        }));

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(At(512)), boundary),
            boundary => Assert.Equal(spoken[512..3568], Assert.IsType<SpeechEnded>(boundary).Samples));
        boundaries.Clear();
        Feed(stream, spoken[..1024], 20000, 319, boundaries);
        Assert.Equal(new SpeechStarted(At(20512)), Assert.Single(boundaries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetOrInterruptionDiscardsThePartialFrameAndPriorSpeech(bool interruption)
    {
        var spoken = SpeechSamples.Vowels(12288);
        using var stream = new SpeechDetector(Pause, TimeSpan.FromSeconds(2));
        List<SpeechBoundary> boundaries = [];
        Feed(stream, spoken[..8671], 0, 319, boundaries);
        Assert.Equal(new SpeechStarted(At(512)), Assert.Single(boundaries));

        if (interruption)
        {
            var failure = stream.Take(new CapturedBlock(spoken[..1], At(9000)), _ =>
                throw new InvalidOperationException("An interrupted delivery emitted a speech boundary."));
            Assert.Equal("Microphone capture was interrupted.", failure);
        }
        else
        {
            stream.Reset();
        }

        boundaries.Clear();
        Feed(stream, new float[5120], 25000, 509, boundaries);
        Assert.Empty(boundaries);
        Feed(stream, spoken[..512], 30120, 319, boundaries);
        Assert.Equal(new SpeechStarted(At(30120)), Assert.Single(boundaries));
    }

    [Theory]
    [InlineData(false, 11376)] // Retained context raises the first score from about 0.26 to 0.75.
    [InlineData(true, 6784)] // The first score is about 0.42, between the continuation and onset thresholds.
    public void ResetRestoresFreshSpeechOnset(bool quietPrimerTail, int probeOffset)
    {
        var spoken = SpeechSamples.Vowels(12288);
        var primer = spoken[..3072];
        if (quietPrimerTail)
        {
            // Isolate the threshold with silence in the 64 samples of retained context.
            Array.Clear(primer, primer.Length - 64, 64);
        }

        var probe = spoken[probeOffset..(probeOffset + 512)].Select(sample => sample * 0.5f).ToArray();
        using var fresh = new SpeechDetector(Pause, TimeSpan.FromSeconds(2));
        using var stream = new SpeechDetector(Pause, TimeSpan.FromSeconds(2));
        List<SpeechBoundary> boundaries = [];

        Feed(fresh, probe, 20000, 512, boundaries);
        Assert.Empty(boundaries);
        Feed(stream, primer, 0, 512, boundaries);
        Assert.Equal(new SpeechStarted(At(512)), Assert.Single(boundaries));

        stream.Reset();
        boundaries.Clear();
        Feed(stream, probe, 20000, 512, boundaries);
        Assert.Empty(boundaries);
    }

    [Fact]
    public void AnObserverExceptionDiscardsTheCapturePeriod()
    {
        var spoken = SpeechSamples.Vowels(12288);
        var failure = new InvalidOperationException("Observer failed.");
        using var stream = new SpeechDetector(Pause, TimeSpan.FromSeconds(2));
        List<SpeechBoundary> boundaries = [];

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() =>
            stream.Take(new CapturedBlock(spoken, Origin), _ => throw failure)));

        Feed(stream, spoken[..1024], 20000, 509, boundaries);
        Assert.Equal(new SpeechStarted(At(20512)), Assert.Single(boundaries));
    }

    [Fact]
    public void ADeliveryFromAnObserverIsRejectedEvenAfterReset()
    {
        using var stream = new SpeechDetector(Pause, TimeSpan.FromMilliseconds(191));
        var spoken = SpeechSamples.Vowels(12288);
        List<SpeechBoundary> boundaries = [];

        Assert.Null(stream.Take(new CapturedBlock(spoken, Origin), boundary =>
        {
            boundaries.Add(boundary);
            if (boundary is SpeechEnded)
            {
                stream.Reset();
                Assert.Throws<InvalidOperationException>(() =>
                    stream.Take(new CapturedBlock(new float[511], At(20000)), _ => true));
            }

            return true;
        }));

        Assert.Equal(2, boundaries.Count);
        boundaries.Clear();
        Feed(stream, spoken[..1024], 20000, 509, boundaries);
        Assert.Equal(new SpeechStarted(At(20512)), Assert.Single(boundaries));
    }

    [Fact]
    public void NonFiniteInputReportsACauseAndDropsTheFailedPeriod()
    {
        var spoken = SpeechSamples.Vowels(1024);
        using var stream = new SpeechDetector(Pause, TimeSpan.FromSeconds(2));
        List<SpeechBoundary> boundaries = [];
        Feed(stream, spoken, 0, 509, boundaries);
        Assert.Equal(new SpeechStarted(At(512)), Assert.Single(boundaries));
        var invalid = Enumerable.Repeat(float.NaN, 512).ToArray();

        var failure = stream.Take(new CapturedBlock(invalid, At(1024)), _ =>
            throw new InvalidOperationException("Invalid inference emitted a speech boundary."));

        Assert.Equal("The speech detector could not process microphone audio.", failure);
        boundaries.Clear();
        Feed(stream, spoken, 20000, 509, boundaries);
        Assert.Equal(new SpeechStarted(At(20512)), Assert.Single(boundaries));
    }

    [Theory]
    [InlineData("healthy", "Speech started at sample 512.")]
    [InlineData("locked-runtime", "The speech detector could not process microphone audio.\nSpeech started at sample 512.")]
    [InlineData("missing-runtime", "The speech detector could not process microphone audio.")]
    [InlineData("damaged-model", "The speech detector could not process microphone audio.")]
    public async Task PackagedDetectorRunsOrReportsTheFixedCause(string scenario, string expected)
    {
        using var layout = new ScratchFolder();
        CopyLayout(layout, scenario);

        var start = new ProcessStartInfo(layout.File("TranslationPortal.exe"))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(SpeechDetectorTests).Assembly.Location;
        start.Environment["TRANSLATIONPORTAL_SPEECH_CHECK"] = scenario;
        using var process = Process.Start(start)!;
        var result = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.Fail("The packaged detector check did not exit.");
        }

        Assert.Empty(await errors);
        Assert.Equal(0, process.ExitCode);
        Assert.Equal(expected, (await result).ReplaceLineEndings("\n").TrimEnd());
    }

    private static void CopyLayout(ScratchFolder layout, string scenario)
    {
        var assemblyNames = Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll").Select(Path.GetFileName);
        string[] files =
        [
            "TranslationPortal.exe", "TranslationPortal.dll", "TranslationPortal.deps.json",
            "TranslationPortal.runtimeconfig.json", "SpeechDetector/silero_vad.onnx",
        ];
        foreach (var name in assemblyNames.OfType<string>().Union(files))
        {
            if (scenario == "missing-runtime" && name == "onnxruntime.dll")
            {
                continue;
            }

            var source = Path.Combine(AppContext.BaseDirectory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(layout.File(name))!);
            File.Copy(source, layout.File(name));
        }

        if (scenario == "damaged-model")
        {
            var modelPath = layout.File("SpeechDetector/silero_vad.onnx");
            var model = File.ReadAllBytes(modelPath);
            model[^1] ^= 1;
            File.WriteAllBytes(modelPath, model);
        }
    }

    private static Instant At(int sample) => new(Origin.Ticks + sample * 625L);

    private static void Feed(SpeechDetector stream, float[] samples, int first, int delivery,
        List<SpeechBoundary> boundaries)
    {
        for (var offset = 0; offset < samples.Length; offset += delivery)
        {
            var end = Math.Min(offset + delivery, samples.Length);
            Assert.Null(stream.Take(new CapturedBlock(samples[offset..end], At(first + offset)), boundary =>
            {
                boundaries.Add(boundary);
                return true;
            }));
        }
    }
}
