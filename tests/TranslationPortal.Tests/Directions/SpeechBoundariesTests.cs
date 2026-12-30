using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class SpeechBoundariesTests
{
    private static readonly Instant Origin = new(732421);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(201);

    [Theory]
    [InlineData(319)]
    [InlineData(512)]
    [InlineData(8192)]
    public void ShortPauseStaysOpenAndLongPauseEndsAtItsCapturedThreshold(int delivery)
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromSeconds(2));
        List<SpeechBoundary> boundaries = [];
        var spoken = SpeechSamples.Vowels(3072);
        var hesitation = new float[1024];
        var silence = new float[4096];
        var origin = 0;

        Feed(silence, false);
        Assert.Empty(boundaries);
        Feed(spoken, true);
        Assert.Equal(new SpeechStarted(At(4096)), Assert.Single(boundaries));
        Feed(hesitation, false);
        Assert.Single(boundaries);
        Feed(spoken, true);
        Feed(silence, false);

        var end = Assert.IsType<SpeechEnded>(Assert.Single(boundaries.Skip(1)));
        Assert.Equal(At(11_264) + Pause, end.At);
        Assert.Equal([.. spoken, .. hesitation, .. spoken, .. silence[..3216]], end.Samples);

        void Feed(float[] samples, bool speech)
        {
            Deliver(stream, samples, origin, delivery, speech, boundaries);
            origin += samples.Length;
        }
    }

    [Theory]
    [InlineData(319)]
    [InlineData(512)]
    [InlineData(8192)]
    public void MaximumContinuesAtTheSameInstantAndKeepsEverySampleInOrder(int delivery)
    {
        var maximum = TimeSpan.FromTicks(730001);
        var pause = TimeSpan.FromMilliseconds(20);
        var stream = new SpeechBoundaries(pause, maximum);
        var spoken = SpeechSamples.Vowels(3799);
        var silence = new float[4096];
        List<SpeechBoundary> boundaries = [];

        Deliver(stream, spoken, 0, delivery, true, boundaries);
        Deliver(stream, silence, spoken.Length, delivery, false, boundaries);

        Assert.Equal(8, boundaries.Count);
        Assert.Equal(new SpeechStarted(Origin), boundaries[0]);
        CheckSplit(1, Origin + maximum, spoken[..1169]);
        CheckSplit(3, Origin + maximum + maximum, spoken[1169..2337]);
        CheckSplit(5, Origin + maximum + maximum + maximum, spoken[2337..3505]);
        var tail = Assert.IsType<SpeechEnded>(boundaries[7]);
        Assert.Equal(At(3799) + pause, tail.At);
        Assert.Equal([.. spoken[3505..], .. silence[..320]], tail.Samples);

        void CheckSplit(int index, Instant at, float[] expected)
        {
            var end = Assert.IsType<SpeechEnded>(boundaries[index]);
            Assert.Equal(at, end.At);
            Assert.Equal(expected, end.Samples);
            Assert.Equal(new SpeechStarted(at), boundaries[index + 1]);
        }
    }

    [Fact]
    public void MaximumDuringAPauseDoesNotStartASilenceOnlyUtterance()
    {
        var stream = new SpeechBoundaries(TimeSpan.FromMilliseconds(51), TimeSpan.FromMilliseconds(73));
        var spoken = SpeechSamples.Vowels(1024);
        var silence = new float[4096];
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, spoken, 0, 512, true, boundaries);
        Deliver(stream, silence, 1024, 512, false, boundaries);

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(Origin), boundary),
            boundary => Assert.Equal(At(1168), Assert.IsType<SpeechEnded>(boundary).At));
    }

    [Theory]
    [InlineData(319)]
    [InlineData(512)]
    [InlineData(8192)]
    public void AnEndCarriesHalfASecondOfTheSoundBeforeItsStartAndNothingAnEarlierUtteranceHolds(int delivery)
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromSeconds(2));
        var sound = Numbered(40_000);
        List<SpeechBoundary> boundaries = [];
        Feed(0, 10_000, false);
        Feed(10_000, 14_000, true);
        Feed(14_000, 21_000, false);
        Feed(21_000, 25_000, true);
        Feed(25_000, 40_000, false);

        // The pause of 201 ms ends the first utterance at 17,216, inside a delivery.
        var ends = boundaries.OfType<SpeechEnded>().ToList();
        Assert.Equal([At(10_000), At(21_000)], boundaries.OfType<SpeechStarted>().Select(start => start.At));
        Assert.Equal([sound[2_000..10_000], sound[17_216..21_000]], ends.Select(end => end.Before));
        Assert.Equal([sound[10_000..17_216], sound[21_000..28_216]], ends.Select(end => end.Samples));

        void Feed(int from, int to, bool speech) => Deliver(stream, sound[from..to], from, delivery, speech, boundaries);
    }

    [Fact]
    public void SpeechCutAtAMaximumCarriesNoneOfTheUtteranceBeforeItAndLaterSpeechAllTheQuietSince()
    {
        // The first maximum, 1,168 samples on, falls in speech; the second in a pause that no speech ends.
        var stream = new SpeechBoundaries(TimeSpan.FromMilliseconds(51), TimeSpan.FromMilliseconds(73));
        var sound = Numbered(8_192);
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, sound[..512], 0, 512, false, boundaries);
        Deliver(stream, sound[512..2_560], 512, 512, true, boundaries);
        Deliver(stream, sound[2_560..5_120], 2_560, 512, false, boundaries);
        Deliver(stream, sound[5_120..5_632], 5_120, 512, true, boundaries);
        Deliver(stream, sound[5_632..], 5_632, 512, false, boundaries);

        var ends = boundaries.OfType<SpeechEnded>().ToList();
        Assert.Equal([sound[..512], [], sound[2_848..5_120]], ends.Select(end => end.Before));
        Assert.Equal([sound[512..1_680], sound[1_680..2_848], sound[5_120..6_288]], ends.Select(end => end.Samples));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoSoundFromBeforeAResetOrAnInterruptionIsCarried(bool interruption)
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromSeconds(2));
        var sound = Numbered(12_000);
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, sound[..3_000], 0, 512, false, boundaries);
        if (interruption)
        {
            Assert.NotNull(stream.Take(new CapturedBlock(sound[3_000..3_500], At(3_001)), false, _ => true));
        }
        else
        {
            stream.Reset();
        }

        Deliver(stream, sound[4_000..4_700], 4_000, 512, false, boundaries);
        Deliver(stream, sound[4_700..6_000], 4_700, 512, true, boundaries);
        Deliver(stream, sound[6_000..], 6_000, 512, false, boundaries);

        Assert.Equal(sound[4_000..4_700], Assert.Single(boundaries.OfType<SpeechEnded>()).Before);
    }

    [Fact]
    public void AMaximumThatConsumesTheLastSampleDoesNotCarryACompletedPauseIntoNewSpeech()
    {
        var maximum = TimeSpan.FromSeconds(1) + TimeSpan.FromTicks(1);
        var stream = new SpeechBoundaries(TimeSpan.FromMilliseconds(500), maximum);
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, SpeechSamples.Vowels(8001), 0, 8001, true, boundaries);
        Deliver(stream, new float[8000], 8001, 8000, false, boundaries);
        Deliver(stream, SpeechSamples.Vowels(500), 16_001, 500, true, boundaries);

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(Origin), boundary),
            boundary => Assert.Equal(Origin + maximum, Assert.IsType<SpeechEnded>(boundary).At),
            boundary => Assert.Equal(new SpeechStarted(At(16_001)), boundary));
    }

    [Theory]
    [InlineData(51, 1600, 1168)]
    [InlineData(28, 1600, 1600)]
    public void SpeechResumingAfterAMaximumKeepsThePauseOriginAndUsesTheNewLimit(int nextPause, int resumes, int nextStart)
    {
        var maximum = TimeSpan.FromMilliseconds(73);
        var cut = At(1168);
        var stream = new SpeechBoundaries(at =>
            new SpeechTiming(TimeSpan.FromMilliseconds(at < cut ? 51 : nextPause), maximum));
        var spoken = SpeechSamples.Vowels(1024);
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, spoken, 0, 512, true, boundaries);
        Deliver(stream, new float[resumes - 1024], 1024, 512, false, boundaries);
        Deliver(stream, spoken[..512], resumes, 512, true, boundaries);

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(Origin), boundary),
            boundary => Assert.Equal(cut, Assert.IsType<SpeechEnded>(boundary).At),
            boundary => Assert.Equal(new SpeechStarted(At(nextStart)), boundary));
    }

    [Fact]
    public void StopAtTheFirstEndDiscardsTheRestOfThatDelivery()
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromMilliseconds(73));
        var spoken = SpeechSamples.Vowels(4153);
        List<SpeechBoundary> boundaries = [];

        Assert.Null(stream.Take(new CapturedBlock(spoken, Origin), true, boundary =>
        {
            boundaries.Add(boundary);
            return boundary is SpeechStarted;
        }));

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(Origin), boundary),
            boundary => Assert.Equal(spoken[..1168], Assert.IsType<SpeechEnded>(boundary).Samples));
        boundaries.Clear();
        Deliver(stream, new float[4096], 7000, 4096, false, boundaries);
        Deliver(stream, spoken[..900], 11_096, 900, true, boundaries);
        Assert.Equal(new SpeechStarted(At(11_096)), Assert.Single(boundaries));
    }

    [Fact]
    public void ResetFromAnEndObserverDiscardsTheRestOfTheDelivery()
    {
        var stream = new SpeechBoundaries(TimeSpan.FromMilliseconds(32), TimeSpan.FromMilliseconds(100));
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, SpeechSamples.Vowels(512), 0, 512, true, boundaries);

        Assert.Null(stream.Take(new CapturedBlock(new float[1024], At(512)), false, boundary =>
        {
            boundaries.Add(boundary);
            if (boundary is SpeechEnded)
            {
                stream.Reset();
            }

            return true;
        }));

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(Origin), boundary),
            boundary => Assert.Equal(At(1024), Assert.IsType<SpeechEnded>(boundary).At));
    }

    [Fact]
    public void AnObserverFailureDiscardsThePartiallyAppliedDelivery()
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromMilliseconds(40));
        var spoken = SpeechSamples.Vowels(640);
        var exception = new InvalidOperationException("Observer failed.");
        List<SpeechBoundary> boundaries = [];

        Assert.Same(exception, Assert.Throws<InvalidOperationException>(() =>
            stream.Take(new CapturedBlock(spoken[..320], Origin), true, _ => throw exception)));
        Deliver(stream, spoken, 320, 320, true, boundaries);
        Deliver(stream, spoken[..320], 960, 320, true, boundaries);

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(At(320)), boundary),
            boundary => Assert.Equal(spoken, Assert.IsType<SpeechEnded>(boundary).Samples),
            boundary => Assert.Equal(new SpeechStarted(At(960)), boundary));
    }

    [Fact]
    public void ResetDiscardsTheOpenUtteranceAndItsPause()
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromSeconds(2));
        var spoken = SpeechSamples.Vowels(1500);
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, spoken, 0, 512, true, boundaries);
        Deliver(stream, new float[1000], 1500, 512, false, boundaries);
        Assert.Single(boundaries);

        stream.Reset();
        boundaries.Clear();
        Deliver(stream, new float[4096], 10_000, 512, false, boundaries);
        Deliver(stream, spoken, 14_096, 512, true, boundaries);
        Deliver(stream, new float[4096], 15_596, 512, false, boundaries);

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(At(14_096)), boundary),
            boundary => Assert.Equal([.. spoken, .. new float[3216]], Assert.IsType<SpeechEnded>(boundary).Samples));
    }

    [Fact]
    public void DiscontinuityReportsAnInterruptionAndDropsEarlierSamples()
    {
        var stream = new SpeechBoundaries(Pause, TimeSpan.FromSeconds(2));
        var spoken = SpeechSamples.Vowels(1500);
        List<SpeechBoundary> boundaries = [];
        Deliver(stream, spoken, 0, 512, true, boundaries);

        var failure = stream.Take(new CapturedBlock(spoken, At(1600)), true, _ =>
            throw new InvalidOperationException("An interrupted capture emitted a boundary."));

        Assert.Equal("Microphone capture was interrupted.", failure);
        Assert.Single(boundaries);
        boundaries.Clear();
        Deliver(stream, spoken, 7000, 512, true, boundaries);
        Assert.Equal(new SpeechStarted(At(7000)), Assert.Single(boundaries));
    }

    [Fact]
    public void PauseAtMaximumEndsWithoutStartingAnUtteranceInSilence()
    {
        var stream = new SpeechBoundaries(TimeSpan.FromMilliseconds(32), TimeSpan.FromMilliseconds(64));
        var spoken = SpeechSamples.Vowels(512);
        List<SpeechBoundary> boundaries = [];

        Deliver(stream, spoken, 0, 512, true, boundaries);
        Deliver(stream, new float[4096], 512, 512, false, boundaries);

        Assert.Collection(boundaries,
            boundary => Assert.Equal(new SpeechStarted(Origin), boundary),
            boundary => Assert.Equal(At(1024), Assert.IsType<SpeechEnded>(boundary).At));
    }

    private static Instant At(int sample) => new(Origin.Ticks + sample * 625L);

    // Every sample tells its own place.
    private static float[] Numbered(int count) => [.. Enumerable.Range(1, count).Select(sample => sample / 65_536f)];

    private static void Deliver(SpeechBoundaries stream, float[] samples, int first, int delivery, bool speech,
        List<SpeechBoundary> boundaries)
    {
        for (var offset = 0; offset < samples.Length; offset += delivery)
        {
            var end = Math.Min(offset + delivery, samples.Length);
            Assert.Null(stream.Take(new CapturedBlock(samples[offset..end], At(first + offset)), speech, boundary =>
            {
                boundaries.Add(boundary);
                return true;
            }));
        }
    }
}
