using TranslationPortal.Directions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// An unbroken run of a recording in which the speech detector hears speech, and the longest part of it, <paramref name="Sure"/>,
/// in which it is sure: a cough can hold it at speech as long as a word does, but seldom sure of it.
/// </summary>
public readonly record struct SpeechRun(TimeSpan Start, TimeSpan End, TimeSpan Sure);

/// <summary>
/// Hears where a whole recording holds speech, with the detector that cuts open mic (Foundations Local inference), so
/// <see cref="RecognizedText"/> can tell words that were said from words Whisper wrote over noise.
/// </summary>
public sealed class SpeechInRecording : IDisposable
{
    // The detector misses a word much below -50 dBFS, which a very quiet microphone carries, and hears it at -20; hiss,
    // room noise and knocks brought up to that level it still hears as none.
    private const double StandardLevel = 0.1;

    // 100 ms above the level taken, so a knock does not hold quiet speech down.
    private const int LouderFrames = 5;
    private const int LevelFrame = SileroVad.SampleRate / 50;

    // The detector is sure from the first of these on, until it falls below the second.
    private const float SureOnset = 0.9f;
    private const float SureSustain = 0.75f;

    // -80 dBFS: sound in a few frames of an otherwise empty recording is not raised without limit.
    private const double LowestLevel = 0.0001;

    // A word needs about this long with the detector's lead into it.
    private const int ShortestStretch = SileroVad.SampleRate / 2;

    // Enough for a soft first or last sound the detector misses. Two seconds already cost short words their certainty.
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(1);

    // The detector has settled well within this long.
    private const int Lead = SileroVad.SampleRate / 2;

    // Two of the detector's frames, with room for rounding: a quiet 「はい」 that begins inside its first sound is heard in
    // pieces this close. Most coughs of a fit are further apart, some by only 0.1 s.
    private static readonly TimeSpan WithinWord = TimeSpan.FromSeconds(0.07);

    // The pieces of a quiet 「はい」 last 0.3 s together. Two coughs that run into each other are as close, and last 0.7 s.
    private static readonly TimeSpan ShortWord = TimeSpan.FromSeconds(0.5);

    // With sound before them the detector hears two such coughs as one sound of 0.67 to 0.83 s, so long that any words pass,
    // and is sure of 0.35 s of it at most. From their own start it hears them apart, and nearly every word whole.
    private static readonly TimeSpan ShortestTwoCoughs = TimeSpan.FromSeconds(0.65);
    private static readonly TimeSpan LongestTwoCoughs = TimeSpan.FromSeconds(0.9);

    // -100 dBFS, below any microphone's own noise: one that gates its noise, or a sound that stops, ends the pause in this.
    private const double DigitalSilence = 0.00001;

    // Fewer frames than this tell too little of the noise around a word, which is then taken to lie 45 dB below it.
    private const int ShortestPause = 5;
    private const double WordOverNoise = 180;

    private readonly SileroVad detector = new();

    /// <summary>
    /// What Whisper is given of <paramref name="samples"/>, mono at 16 kHz, and every run of speech in it. Open mic starts
    /// its recordings half a second before the first word at most, and inside it where nothing came before, which costs a lone
    /// short word its certainty: one that begins within that time is heard with part of the pause its recording ends in put
    /// before it, or with noise as faint where that part holds digital silence, which hides the start of a quiet word.
    /// </summary>
    public (float[] Samples, IReadOnlyList<SpeechRun> Speech) Hear(float[] samples, CancellationToken abandon)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var (given, speech) = Prepare(samples, abandon);
        // Two coughs count as a short word, not as nothing: Whisper opens them below 0.3, and the few words heard so above it.
        return (given, [.. speech.Select(run => MayBeTwoCoughs(run, given, abandon) ? run with { End = run.Start + ShortWord } : run)]);
    }

    private bool MayBeTwoCoughs(SpeechRun run, float[] samples, CancellationToken abandon) =>
        run.Sure < RecognizedText.CertainSure && run.End - run.Start >= ShortestTwoCoughs && run.End - run.Start <= LongestTwoCoughs
        && Runs(samples[SampleAt(run.Start)..SampleAt(run.End)], abandon).All(piece => piece.End - piece.Start < ShortestTwoCoughs);

    private (float[] Samples, IReadOnlyList<SpeechRun> Speech) Prepare(float[] samples, CancellationToken abandon)
    {
        var speech = Runs(samples, abandon);
        // Several words are no lone word, and a fit of coughing heard from earlier makes Whisper repeat itself, each time surer.
        if (speech.Count > 0 && (SampleAt(speech[0].Start) >= Lead || !IsOneWord(speech)))
        {
            return Around(samples, speech);
        }

        // The later half of the pause, since the earlier can hold a soft end of the word that the detector misses.
        var end = speech.Count == 0 ? 0 : SampleAt(speech[^1].End);
        var pause = samples[^Math.Min(Lead, (samples.Length - end) / 2)..];
        if (speech.Count > 0 && FrameLevels(pause).Any(level => level < DigitalSilence))
        {
            // The speech stays what the detector hears without the noise: after it, it also hears coughs it is else deaf to.
            return Around([.. NoiseLike(samples, end), .. samples], Later(speech, Lead));
        }

        float[] led = [.. pause, .. samples];
        var heard = Runs(led, abandon);
        // The detector can find a word only now, at the end of a hold released on it. What was copied is then no pause, and
        // Whisper would be given the word twice.
        var isPause = heard.Count > 0 && heard[0].End > At(pause.Length) && heard[^1].End <= At(samples.Length);
        if (!isPause)
        {
            return Around(samples, speech);
        }

        // Longer pieces stay as heard without the pause: after it two coughs are heard as one, so long that any words pass.
        var longPieces = speech.Count > 1 && speech[^1].End - speech[0].Start >= ShortWord;
        return Around(led, longPieces ? Later(speech, pause.Length) : heard);
    }

    /// <summary>The same runs once <paramref name="samples"/> samples are put before their recording.</summary>
    private static IReadOnlyList<SpeechRun> Later(IReadOnlyList<SpeechRun> speech, int samples) =>
        [.. speech.Select(run => run with { Start = run.Start + At(samples), End = run.End + At(samples) })];

    /// <summary>Whether the runs of <paramref name="speech"/> are so close that they are pieces of one word.</summary>
    private static bool IsOneWord(IReadOnlyList<SpeechRun> speech) =>
        speech.Zip(speech.Skip(1)).All(pair => pair.Second.Start - pair.First.End < WithinWord);

    // Noise as loud as most of the second after a word that ends at a sample, silence aside. The same recording always gets
    // the same noise.
    private static float[] NoiseLike(float[] samples, int end)
    {
        var levels = FrameLevels(samples.AsSpan(end, Math.Min(SileroVad.SampleRate, samples.Length - end)))
            .Where(level => level >= DigitalSilence).Order().ToList();
        var level = levels.Count < ShortestPause ? LevelOf(samples) / WordOverNoise : levels[levels.Count / 2];
        var random = new Random(1);
        // The mean power of three uniform draws about zero is a quarter, so twice their sum has the level asked.
        return [.. Enumerable.Range(0, Lead).Select(_ => (float)((random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5) * 2 * level))];
    }

    /// <summary>
    /// Every run of speech in <paramref name="samples"/>, mono at 16 kHz, in order. Each stretch in which none was heard is
    /// listened to once more at its own level, so a loud phrase does not hide one far quieter in the same recording.
    /// </summary>
    public IReadOnlyList<SpeechRun> Runs(float[] samples, CancellationToken abandon)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var heard = RunsWithin(samples, 0, samples.Length, abandon);
        List<(int First, int End, int Sure)> runs = [.. heard];
        for (var i = 0; heard.Count > 0 && i <= heard.Count; i++)
        {
            var (from, to) = (i == 0 ? 0 : heard[i - 1].End, i == heard.Count ? samples.Length : heard[i].First);
            if (to - from >= ShortestStretch)
            {
                runs.AddRange(RunsWithin(samples, from, to, abandon));
            }
        }

        return [.. runs.Order().Select(run => new SpeechRun(At(run.First), At(run.End), At(run.Sure)))];
    }

    private List<(int First, int End, int Sure)> RunsWithin(float[] samples, int from, int to, CancellationToken abandon)
    {
        detector.Reset();
        var gain = (float)(StandardLevel / Math.Max(LowestLevel, LevelOf(samples.AsSpan(from, to - from))));
        List<(int First, int End, int Sure)> runs = [];
        int? start = null;
        var (sure, longest) = (0, 0);
        for (var first = from; first < to; first += SileroVad.FrameLength)
        {
            abandon.ThrowIfCancellationRequested();
            var frame = new float[SileroVad.FrameLength];
            var count = Math.Min(frame.Length, to - first);
            for (var i = 0; i < count; i++)
            {
                var sample = samples[first + i] * gain;
                frame[i] = float.IsFinite(sample) ? Math.Clamp(sample, -1, 1) : 0;
            }

            if (detector.Classify(frame))
            {
                start ??= first;
                sure = SileroVad.Holds(sure > 0, detector.Probability, SureOnset, SureSustain) ? sure + count : 0;
                longest = Math.Max(longest, sure);
            }
            else if (start is { } began)
            {
                runs.Add((began, first, longest));
                start = null;
                (sure, longest) = (0, 0);
            }
        }

        if (start is { } open)
        {
            runs.Add((open, to, longest));
        }

        return runs;
    }

    /// <summary>
    /// The recording from a little before its first <paramref name="speech"/> to a little after its last, with every pause
    /// between, and that speech where it now lies; the whole recording when it holds none. Whisper is far less sure of a
    /// quiet word, and mishears it more, the longer the noise it is given around it.
    /// </summary>
    public static (float[] Samples, IReadOnlyList<SpeechRun> Speech) Around(float[] samples, IReadOnlyList<SpeechRun> speech)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(speech);
        if (speech.Count == 0)
        {
            return (samples, speech);
        }

        var first = Math.Max(0, SampleAt(speech[0].Start - Margin));
        var end = Math.Min(samples.Length, SampleAt(speech[^1].End + Margin));
        return (samples[first..end], [.. speech.Select(run => run with { Start = run.Start - At(first), End = run.End - At(first) })]);
    }

    public void Dispose() => detector.Dispose();

    // The RMS of the loudest 20 ms once the few louder frames are left out.
    private static double LevelOf(ReadOnlySpan<float> samples)
    {
        var levels = FrameLevels(samples);
        levels.Sort((one, other) => other.CompareTo(one));
        return levels.Count == 0 ? 0 : levels[Math.Min(levels.Count - 1, LouderFrames)];
    }

    // The RMS of each 20 ms.
    private static List<double> FrameLevels(ReadOnlySpan<float> samples)
    {
        List<double> levels = [];
        for (var first = 0; first < samples.Length; first += LevelFrame)
        {
            var power = 0d;
            var frame = samples[first..Math.Min(samples.Length, first + LevelFrame)];
            foreach (var sample in frame)
            {
                power += float.IsFinite(sample) ? (double)sample * sample : 0;
            }

            levels.Add(Math.Sqrt(power / frame.Length));
        }

        return levels;
    }

    private static int SampleAt(TimeSpan time) => (int)(time.TotalSeconds * SileroVad.SampleRate);

    private static TimeSpan At(int sample) => TimeSpan.FromSeconds((double)sample / SileroVad.SampleRate);
}
