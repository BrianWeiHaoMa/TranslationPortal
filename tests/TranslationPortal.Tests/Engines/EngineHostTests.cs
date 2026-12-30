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
        using var steps = new HeldHostStep();
        using var host = new RealEngineHost(EngineHostWire.CpuBuildsOnly);
        await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);
        steps.HoldNextRecognition();
        var held = host.Send(EngineHostWire.Recognize, language: "en", samples: RealLocalEngine.Noise(600));
        steps.WaitUntilRunning();
        var waiting = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        var next = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        steps.WaitUntilQueued(2);
        host.Abandon(waiting);
        steps.WaitUntilAbandoned();
        host.Abandon(held);
        steps.WaitUntilAbandoned();
        steps.Release();

        // A host that only discarded the answer would end the held step with its result, not as abandoned, and one
        // that let the model finish first would answer only after every window.
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(held, TimeSpan.FromSeconds(20))).Cause);
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(waiting, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, (await host.Answer(next, Generous)).Cause);
    }

    [Fact]
    public async Task Abandoning_a_queued_step_while_an_earlier_step_runs_answers_abandoned_once_immediately_and_never_again_on_drain()
    {
        using var steps = new HeldHostStep();
        using var host = new RealEngineHost(EngineHostWire.CpuBuildsOnly);
        await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);
        steps.HoldNextRecognition();
        var held = host.Send(EngineHostWire.Recognize, language: "en", samples: RealLocalEngine.Noise(1));
        steps.WaitUntilRunning();

        var queuedAbandoned = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        var queuedAfter = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        steps.WaitUntilQueued(2);
        host.Abandon(queuedAbandoned);
        // Duplicate and unknown abandons must emit nothing.
        host.Abandon(queuedAbandoned);
        host.Abandon(999_999);

        var abandonedAnswer = await host.Answer(queuedAbandoned, Generous);
        Assert.Equal(EngineHostWire.Causes.Abandoned, abandonedAnswer.Cause);
        Assert.False(host.HasAnswered(held), "The queued abandon waited for the running step to finish.");

        steps.Release();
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

    // What large-v3-turbo and the speech detector gave over a recording: how probable the opening, and for how many seconds
    // speech was heard and the detector was sure of it. A word whose third number is 0 is kept without the detector being sure.
    [Theory]
    [InlineData(0.58, 0, 0, false)] // nine seconds of hiss, told Japanese: 「ご視聴ありがとうございました」
    [InlineData(0.82, 0, 0, false)] // hiss at -65 dBFS, told Spanish: "Gracias."
    [InlineData(0.29, 0.45, 0, false)] // a generated cough, told Japanese: 「ああ」
    [InlineData(0.38, 0.45, 0, false)] // a generated cough, told Spanish: "Ah..."
    [InlineData(0.17, 0.35, 0.29, false)] // a generated cough inside quiet, told Japanese: 「あ」
    [InlineData(0.30, 0.32, 0.19, false)] // the same cough as open mic cuts it
    [InlineData(0.91, 0.16, 0, true)] // a quiet 「はい」 as open mic cuts it, heard in pieces after part of its pause
    [InlineData(0.71, 0.16, 0, false)] // the same with nothing put before it
    [InlineData(0.37, 0.22, 0, false)] // a real fit of coughing heard in pieces as close, told Spanish: "Cough, cough, cough."
    [InlineData(0.18, 0.42, 0.16, false)] // a real cough, told Japanese: 「ご視聴ありがとうございました」
    [InlineData(0.57, 0.35, 0, true)] // a real "Go."
    [InlineData(0.35, 0.32, 0.29, true)] // a real "Stop." as open mic cuts it
    [InlineData(0.23, 0.45, 0.38, true)] // "Sí."
    [InlineData(0.94, 0.03, 0, true)] // 「はい」 whispered
    [InlineData(0.72, 0.32, 0, true)] // 「はい」 in a noisy hold of 20 seconds
    [InlineData(0.49, 0.51, 0, true)] // "No"
    [InlineData(0.23, 0.64, 0, true)] // 「好」
    [InlineData(0.16, 0.99, 0, true)] // "Thanks for watching!"
    [InlineData(0.20, 1.66, 0, true)] // a sentence at -48 dBFS after a cough
    public void Words_were_said_when_they_open_surely_or_the_detector_hears_long_or_sure_enough_speech(
        double opening, double heard, double sure, bool said) =>
        Assert.Equal(said, RecognizedText.WasSaid(opening, TimeSpan.FromSeconds(heard), TimeSpan.FromSeconds(sure)));

    [Fact]
    public void A_phrase_known_to_be_invented_is_dropped_over_noise_and_kept_when_it_was_said()
    {
        const string phrase = "ご視聴ありがとうございました";

        Assert.Null(RecognizedText.From([Segment(phrase, 0, 9, 0.58f)], []));
        Assert.Equal(phrase, RecognizedText.From([Segment(phrase, 0, 2, 0.99f)], [Run(0.5, 2.4)]));
    }

    [Fact]
    public void Words_invented_in_a_pause_are_dropped_and_the_speech_on_both_sides_stays()
    {
        RecognizedSegment[] segments = [Segment("左の建物に入った", 0, 3, 0.68f), Segment("はい", 3, 13, 0.51f), Segment("まだいる", 13, 15, 0.5f)];

        Assert.Equal("左の建物に入った まだいる", RecognizedText.From(segments, [Run(0.5, 2.2), Run(13.2, 14)]));
        Assert.Equal("左の建物に入った", RecognizedText.From(segments, [Run(0.5, 2.2)]));
    }

    [Fact]
    public void Speech_far_from_the_time_of_a_segment_does_not_make_its_words_said()
    {
        Assert.Null(RecognizedText.From([Segment("はい", 110, 112, 0.51f)], [Run(1, 2)]));
        Assert.Equal("はい", RecognizedText.From([Segment("はい", 0, 1, 0.94f), Segment("はい", 100, 101, 0.51f)], [Run(0.5, 1), Run(50, 52)]));
        Assert.Equal("はい", RecognizedText.From([Segment("はい", 0, 1, 0.51f)], [Run(1, 1.7)]));
    }

    [Fact]
    public void One_run_of_speech_counts_for_both_segments_that_share_it()
    {
        Assert.Equal("Yes please", RecognizedText.From([Segment("Yes", 0, 1, 0.2f), Segment(" please", 1, 2, 0.2f)], [Run(0.6, 1.4)]));
        Assert.Equal("Yes", RecognizedText.From([Segment("Yes", 0, 1, 0.2f), Segment(" please", 1, 2, 0.2f)], [Run(0.2, 1.1)]));
    }

    [Fact]
    public void The_time_the_detector_is_sure_counts_for_the_segment_that_holds_the_run_and_for_no_other()
    {
        Assert.Null(RecognizedText.From([Segment("Stop.", 0, 1, 0.35f)], [Run(0.4, 0.72)]));
        Assert.Equal("Stop.", RecognizedText.From([Segment("Stop.", 0, 1, 0.35f)], [Run(0.4, 0.72, sure: 0.29)]));
        // A breath after the word, over which Whisper writes the word again: the detector was sure of the word alone.
        Assert.Equal("Yes", RecognizedText.From([Segment("Yes", 0, 0.7, 0.9f), Segment(" Yes", 0.7, 1.4, 0.6f)], [Run(0.2, 0.9, sure: 0.42)]));
    }

    [Fact]
    public void A_quiet_phrase_is_heard_before_and_after_one_far_louder_in_the_same_recording()
    {
        using var hearing = new SpeechInRecording();
        var quiet = AtLevel(SpeechSamples.Vowels(12_800), -60);
        var pause = new float[3 * 16_000];
        float[] recording = [.. pause, .. quiet, .. pause, .. AtLevel(SpeechSamples.Vowels(12_800), -13), .. pause, .. quiet, .. pause];

        var heard = hearing.Runs(recording, CancellationToken.None).Where(run => run.End - run.Start > TimeSpan.FromSeconds(0.7));

        Assert.Equal([3, 7, 11], heard.Select(run => Math.Round(run.Start.TotalSeconds)));
    }

    [Fact]
    public void Whisper_is_given_the_speech_with_a_second_of_the_recording_around_it_and_a_recording_without_any_whole()
    {
        float[] recording = [.. Enumerable.Range(0, 20 * 16_000)];

        var (spoken, speech) = SpeechInRecording.Around(recording, [Run(5, 6), Run(16, 17)]);
        var (start, early) = SpeechInRecording.Around(recording, [Run(0.5, 19.5)]);

        Assert.Equal(recording[(4 * 16_000)..(18 * 16_000)], spoken);
        Assert.Equal([Run(1, 2), Run(12, 13)], speech);
        Assert.Equal(recording, start);
        Assert.Equal([Run(0.5, 19.5)], early);
        Assert.Same(recording, SpeechInRecording.Around(recording, []).Samples);
    }

    [Fact]
    public void A_recording_that_begins_inside_a_word_is_heard_with_part_of_its_closing_pause_before_it()
    {
        using var hearing = new SpeechInRecording();
        var room = AtLevel(RealLocalEngine.Noise(1), -58);
        var word = AtLevel(SpeechSamples.Vowels(8_000), -40);
        float[] cut = [.. word, .. room[..12_800]];
        float[] held = [.. room, .. word, .. room];

        var (spoken, speech) = hearing.Hear(cut, CancellationToken.None);

        var lead = spoken.Length - cut.Length;
        Assert.InRange(lead, 4_800, 8_000);
        Assert.Equal(cut, spoken[lead..]);
        Assert.Equal(cut[^lead..], spoken[..lead]);
        Assert.InRange(Assert.Single(speech).Start.TotalSeconds, (lead / 16_000d) - 0.1, (lead / 16_000d) + 0.1);

        Assert.Equal(held, hearing.Hear(held, CancellationToken.None).Samples);
        Assert.Equal(word, hearing.Hear(word, CancellationToken.None).Samples);
        Assert.Same(room, hearing.Hear(room, CancellationToken.None).Samples);
    }

    [Theory]
    [InlineData(6_400, -79)] // silence once the word's own noise has faded, as when what is played stops
    [InlineData(0, -86)] // at once, as a microphone that gates its noise ends a word: 45 dB below the word
    public void A_pause_that_ends_in_digital_silence_puts_none_of_it_before_the_word(int noisy, double level)
    {
        using var hearing = new SpeechInRecording();
        var room = AtLevel(RealLocalEngine.Noise(1), -79);
        float[] cut = [.. AtLevel(SpeechSamples.Vowels(5_120), -44), .. room[..noisy], .. new float[19_200 - noisy]];

        var (spoken, speech) = hearing.Hear(cut, CancellationToken.None);

        Assert.Single(speech);
        Assert.Equal(cut[..(spoken.Length - 8_000)], spoken[8_000..]);
        foreach (var part in spoken[..8_000].Chunk(1_600))
        {
            Assert.InRange(LevelOf(part), level - 3, level + 3);
        }
    }

    // The shape a quiet 「はい」 has when open mic cuts it inside its first sound: two short sounds, the detector sure of neither.
    [Theory]
    [InlineData(1_000, true)]
    [InlineData(4_000, false)]
    public void Pieces_of_one_word_are_heard_after_its_pause_and_sounds_further_apart_are_not(int apart, bool oneWord)
    {
        using var hearing = new SpeechInRecording();
        var room = AtLevel(RealLocalEngine.Noise(2), -79);
        var sounds = AtLevel([.. SpeechSamples.Vowels(1_000), .. new float[apart], .. SpeechSamples.Vowels(2_400)], -44);
        var cut = room[..(sounds.Length + 12_800)].Select((sample, i) => i < sounds.Length ? sample + sounds[i] : sample).ToArray();
        var pieces = hearing.Runs(cut, CancellationToken.None);
        Assert.Equal(2, pieces.Count);

        var (spoken, speech) = hearing.Hear(cut, CancellationToken.None);

        var given = spoken.Length - cut.Length;
        Assert.Equal(oneWord, given > 0);
        if (oneWord)
        {
            Assert.Equal([.. cut[^given..], .. cut], spoken);
            Assert.InRange(speech[0].Start.TotalSeconds, (given / 16_000d) - 0.1, (given / 16_000d) + 0.1);
            // Judged as the one word it is then heard as, which an opening too unsure for either piece can pass.
            Assert.Equal(hearing.Runs(spoken, CancellationToken.None), speech);
            Assert.True(speech.Max(run => run.End - run.Start) > pieces.Max(run => run.End - run.Start));
        }
    }

    [Fact]
    public void What_the_detector_hears_only_after_the_noise_put_before_a_cough_does_not_count_for_it()
    {
        using var hearing = new SpeechInRecording();
        float[] cough = [.. AtLevel(SpeechSamples.Cough(17), -25), .. AtLevel(RealLocalEngine.Noise(1), -62)[..3_200], .. new float[9_600]];

        var (spoken, speech) = hearing.Hear(cough, CancellationToken.None);

        Assert.True(spoken.Length > cough.Length);
        Assert.NotEqual(TimeSpan.Zero, hearing.Runs(spoken, CancellationToken.None).Max(run => run.Sure));
        Assert.Equal(TimeSpan.Zero, Assert.Single(speech).Sure);
        Assert.Equal(Assert.Single(hearing.Runs(cough, CancellationToken.None)).Start + TimeSpan.FromSeconds((spoken.Length - cough.Length) / 16_000d), speech[0].Start);
    }

    // As close as the pieces of a quiet word, and after the pause heard as one long word, over which any words would pass.
    [Theory]
    [InlineData(6)]
    [InlineData(22)]
    public void Two_coughs_that_run_into_each_other_are_judged_as_heard_without_the_pause_put_before_them(int seed)
    {
        using var hearing = new SpeechInRecording();
        var cough = AtLevel(SpeechSamples.Cough(seed), -25);
        float[] coughs = [.. cough, .. cough, .. AtLevel(RealLocalEngine.Noise(1), -62)[..12_800]];
        var alone = hearing.Runs(coughs, CancellationToken.None);
        Assert.Equal(2, alone.Count);

        var (spoken, speech) = hearing.Hear(coughs, CancellationToken.None);

        var given = TimeSpan.FromSeconds((spoken.Length - coughs.Length) / 16_000d);
        Assert.True(given > TimeSpan.Zero);
        Assert.Equal(alone.Select(run => run with { Start = run.Start + given, End = run.End + given }), speech);
    }

    // Open mic puts the half second before its utterance in the recording, after which the detector hears both as one sound.
    [Theory]
    [InlineData(7, 7_616)]
    [InlineData(16, 7_744)]
    public void Two_coughs_heard_as_one_long_sound_after_the_room_before_them_count_as_a_short_word(int seed, int before)
    {
        using var hearing = new SpeechInRecording();
        var room = AtLevel(RealLocalEngine.Noise(3), -62);
        var cough = AtLevel(SpeechSamples.Cough(seed), -25);
        float[] two = [.. cough, .. cough];
        var coughs = room[..(before + two.Length + 12_800)].Select((sample, i) => i >= before && i < before + two.Length ? sample + two[i - before] : sample).ToArray();
        // Whisper opens the 「あ」 it writes over such a pair at up to 0.28.
        Assert.Contains(hearing.Runs(coughs, CancellationToken.None), run => RecognizedText.WasSaid(0.28, run.End - run.Start, run.Sure));

        var (spoken, speech) = hearing.Hear(coughs, CancellationToken.None);

        Assert.Equal(coughs, spoken);
        Assert.InRange(speech[0].Start.TotalSeconds, 0.4, 0.6);
        Assert.DoesNotContain(speech, run => RecognizedText.WasSaid(0.28, run.End - run.Start, run.Sure));
        Assert.Contains(speech, run => RecognizedText.WasSaid(0.35, run.End - run.Start, run.Sure));
    }

    [Fact]
    public void Nothing_is_put_before_a_fit_of_coughing_or_a_word_that_ends_its_recording()
    {
        using var hearing = new SpeechInRecording();
        var room = AtLevel(RealLocalEngine.Noise(1), -58);
        var cough = AtLevel(SpeechSamples.Cough(14), -30);
        float[] fit = [.. cough, .. room[..6_400], .. cough, .. room[..12_800]];

        Assert.Equal(fit, hearing.Hear(fit, CancellationToken.None).Samples);

        // The detector hears these only with their own end put before them: the first then twice, the second in the copy alone.
        foreach (var (pause, length) in new[] { (5_600, 800), (5_280, 400) })
        {
            float[] releasedOnIt = [.. room[..pause], .. AtLevel(SpeechSamples.Vowels(length), -40)];
            Assert.Same(releasedOnIt, hearing.Hear(releasedOnIt, CancellationToken.None).Samples);
        }
    }

    [Fact]
    public void The_detector_is_sure_of_most_of_a_word_and_of_a_cough_only_briefly()
    {
        using var hearing = new SpeechInRecording();
        var room = AtLevel(RealLocalEngine.Noise(1), -62);

        var heard = hearing.Runs(
            [.. room, .. AtLevel(SpeechSamples.Vowels(6_720), -22), .. room, .. AtLevel(SpeechSamples.Cough(14), -22), .. room],
            CancellationToken.None);
        var word = heard[0];
        var cough = heard.Where(run => run.Start > TimeSpan.FromSeconds(2)).MaxBy(run => run.End - run.Start);

        Assert.InRange(word.Sure.TotalSeconds, 0.35, 0.45);
        Assert.InRange((cough.End - cough.Start).TotalSeconds, 0.22, 0.45);
        Assert.InRange(cough.Sure.TotalSeconds, 0.05, 0.2);

        // Released in the middle of a word, whose last frame the detector is given is then partly empty.
        var released = hearing.Runs([.. room, .. AtLevel(SpeechSamples.Vowels(2_600), -40)], CancellationToken.None)[^1];
        Assert.InRange(released.Sure, TimeSpan.FromTicks(1), released.End - released.Start);
    }

    [Fact]
    public void A_segment_opens_with_its_first_letter_and_what_comes_before_it()
    {
        RecognizedSegment sure = new(" ¿Dónde", TimeSpan.Zero, TimeSpan.FromSeconds(1), [new(" ¿", 0.9f), new("D", 0.9f), new("ónde", 0.1f)]);
        RecognizedSegment guessed = sure with { Tokens = [new(" ¿", 0.9f), new("D", 0.3f), new("ónde", 1)] };

        Assert.Equal(0.81, sure.Opening, 3);
        Assert.Equal(0.27, guessed.Opening, 3);
    }

    [Theory]
    [InlineData(-20)]
    [InlineData(-45)]
    [InlineData(-62)]
    public void Speech_over_hiss_is_heard_whole_at_any_level_and_hiss_alone_never(double level)
    {
        using var hearing = new SpeechInRecording();
        var hiss = AtLevel(RealLocalEngine.Noise(3), level - 12);
        var speech = AtLevel(SpeechSamples.Vowels(12_800), level);
        var recording = hiss.Select((sample, i) => i is >= 16_000 and < 28_800 ? sample + speech[i - 16_000] : sample).ToArray();

        var heard = Assert.Single(hearing.Runs(recording, CancellationToken.None));
        Assert.InRange(heard.Start.TotalSeconds, 0.9, 1.1);
        Assert.InRange((heard.End - heard.Start).TotalSeconds, 0.9, 1.1);

        // A recording that ends in the middle of speech leaves none of it to be heard in the next.
        hearing.Runs(AtLevel(SpeechSamples.Vowels(24_000), level), CancellationToken.None);
        Assert.Empty(hearing.Runs(hiss, CancellationToken.None));
    }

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

    private static RecognizedSegment Segment(string text, double start, double end, float opening) =>
        new(text, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), [new(text[..1], opening), new(text[1..], 1)]);

    private static SpeechRun Run(double start, double end, double sure = 0) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), TimeSpan.FromSeconds(sure));

    private static double LevelOf(float[] samples) => 10 * Math.Log10(samples.Average(sample => (double)sample * sample));

    /// <summary>The samples with their mean power brought to <paramref name="level"/> dBFS.</summary>
    private static float[] AtLevel(float[] samples, double level)
    {
        var gain = Math.Pow(10, level / 20) / Math.Sqrt(samples.Average(sample => (double)sample * sample));
        return [.. samples.Select(sample => (float)(sample * gain))];
    }
}
