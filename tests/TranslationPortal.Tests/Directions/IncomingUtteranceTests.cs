using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Incoming utterance segmentation under incoming pause/maximum settings (G9, G10), ordered headphone voicing at
/// IncomingVoiceVolume (G13), stop/discard on turning off (G13), page acknowledgment and replay (G18), and incoming
/// lag limits before and at headphones (G15, G15/G27).
/// </summary>
public sealed class IncomingUtteranceTests
{
    private const int Rate = CapturedBlock.SampleRate;

    [Fact]
    public void Incoming_starts_off_cuts_at_incoming_settings_waits_for_acknowledgment_and_voices_at_incoming_volume()
    {
        using var rig = new DirectionsRig();
        Assert.False(rig.View.Incoming.On);

        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        // Set outgoing open-mic settings far different from incoming settings to prove incoming uses its own.
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(5000).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(60_000).IsSaved);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(250).IsSaved);
        Assert.True(rig.Settings.SetIncomingMaximumMilliseconds(1000).IsSaved);
        Assert.True(rig.Settings.SetIncomingVoiceVolume(0.5).IsSaved);
        rig.Settle();

        Assert.True(rig.SwitchIncoming(true).Accepted);
        var speech = SpeechSamples.Vowels(2 * Rate);
        var origin = app.LoopbackEndpoint!.Feed([.. speech, .. new float[Rate]]);
        rig.Advance(Ms(2500));

        // Continuous 2s speech under 1s incoming max produces two incoming utterances.
        Assert.True(rig.Entries.Count >= 2);
        Assert.Equal(Direction.Incoming, rig.Entry(1).Direction);
        Assert.Equal(Direction.Incoming, rig.Entry(2).Direction);

        rig.EndRecognize("first friend line");
        var firstTranslate = rig.EndTranslate("最初の翻訳");
        Assert.Equal(Language.English, firstTranslate.From);
        Assert.Equal(Language.Japanese, firstTranslate.To);
        var firstSynth = rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, Ms(200)));
        Assert.Equal(Language.Japanese, firstSynth.Language);

        rig.EndRecognize("second friend line");
        rig.EndTranslate("二番目の翻訳");
        rig.EndSynthesize(DirectionsRig.ClipAt(-0.4f, Ms(200)));

        // Unacknowledged: headphones remain silent; acknowledging #2 before #1 still waits for #1.
        rig.Acknowledge(2);
        rig.Advance(Ms(100));
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Null(rig.Entry(1).Delay);

        // Page reload replays all entries and re-acknowledging #1 unlocks ordered voicing.
        var entriesBeforeReload = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.True(rig.Entries.Count >= entriesBeforeReload + 2);

        rig.Acknowledge(1);
        rig.Advance(Ms(600));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.True(rig.Entry(1).Delay >= TimeSpan.Zero);

        // Clip amplitude 0.4 * IncomingVoiceVolume 0.5 = 0.2 on headphones, and nothing on virtual mic.
        var heard = Signals.NonSilent(Signals.Channel(headphones.HandedToEveryStream, 2, 0));
        Assert.Contains(heard, sample => Math.Abs(sample - 0.2f) < 0.01f);
        Assert.Contains(heard, sample => Math.Abs(sample - (-0.2f)) < 0.01f);
        Assert.Empty(rig.ClipFrames());
        _ = origin;
    }

    [Fact]
    public void Turning_incoming_off_cuts_short_a_playing_clip_and_marks_waiting_and_unstarted_utterances_not_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetIncomingMaximumMilliseconds(1000).IsSaved);
        rig.Settle();

        Assert.True(rig.SwitchIncoming(true).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(2 * Rate), .. new float[Rate]]);
        rig.Advance(Ms(2500));

        rig.EndRecognize("playing now");
        rig.EndTranslate("再生中");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, Ms(1000)));
        // Advance enough for #1 to start playing, while #2 is still in recognize.
        rig.Advance(Ms(100));
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.Null(rig.Entry(1).Outcome);

        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.Advance(Ms(100));

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
    }

    [Fact]
    public void Turning_incoming_off_before_first_sample_plays_marks_the_stopped_clip_not_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        Assert.True(rig.SwitchIncoming(true).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));

        rig.EndRecognize("queued clip");
        rig.EndTranslate("キュー");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, Ms(400)));
        // Turn off immediately before any render period plays its first sample.
        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.Advance(Ms(100));

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).Delay);
    }

    [Fact]
    public void Incoming_lag_limit_expires_utterances_before_handover_and_at_headphones_while_null_allows_any_delay()
    {
        using var rig = new DirectionsRig();
        var (app, headphones) = rig.MakeIncomingReady(lagLimitMilliseconds: 2000, silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        Assert.True(rig.SwitchIncoming(true).Accepted);

        // Utterance 1: expires before hand-over while waiting for page acknowledgment.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("first late");
        rig.EndTranslate("遅れ1");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(200)));

        rig.Advance(Ms(2100));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).Delay);
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        // Utterance 2: handed over just before limit, but headphones render-ahead (20 ms) pushes start past limit.
        var secondOrigin = app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        var secondRecognize = rig.EndRecognize("second endpoint expire");
        // Exact detected end instant: onset (512 samples) + captured sample count at 16 kHz.
        var secondEnd = secondOrigin.PlusFrames(512 + secondRecognize.Samples.Length, Rate);
        rig.EndTranslate("遅れ2");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(200)));
        // Advance to 10 ms before LatestStart (2000 ms after secondEnd): Directions hands over in time,
        // but headphones' 20 ms render-ahead expires it at Audio!
        rig.Advance(secondEnd + Ms(1990) - rig.Clock.Now);
        rig.Acknowledge(2);
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(2).Delay);
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        // Clear lag limit to null: a long-delayed utterance still voices whole.
        Assert.True(rig.Settings.SetIncomingLagLimitMilliseconds(null).IsSaved);
        rig.Settle();
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("no limit");
        rig.EndTranslate("制限なし");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(200)));
        rig.Advance(Ms(3000));
        rig.Acknowledge(3);
        rig.Advance(Ms(400));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
