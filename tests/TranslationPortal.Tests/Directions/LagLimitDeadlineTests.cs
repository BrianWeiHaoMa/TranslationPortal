using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The outgoing lag limit counts from the instant the utterance ended (the G15/G27 entry): the stamped release, the
/// pause reaching its length, or the maximum cut; and the limit is the one in effect when the utterance began.
/// </summary>
public sealed class LagLimitDeadlineTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const int Limit = 2000;
    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);

    [Fact]
    public void A_late_release_report_counts_from_the_stamped_release_while_the_clip_waits_for_the_page()
    {
        using var rig = StartTranslating(Limit);
        var released = LateReleasedHold(rig);
        Synthesize(rig);

        rig.Clock.Advance(released + Ms(Limit) - rig.Clock.Now);
        rig.Settle();
        Assert.Null(rig.Entry(1).Outcome);

        rig.Clock.Advance(OneTick);
        rig.Settle();
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void A_late_release_report_does_not_move_the_deadline_audio_judges_by()
    {
        using var rig = StartTranslating(Limit);
        var released = LateReleasedHold(rig);
        Synthesize(rig);

        // Handed 10 ms before the deadline, the cable's next frame plays 20 ms later: 10 ms beyond the true deadline,
        // and inside one moved by the 20 ms of blocks handled before the release report.
        rig.Advance(released + Ms(Limit - 10) - rig.Clock.Now);
        rig.Acknowledge(1);
        rig.Advance(Ms(500));

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).Delay);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void A_clip_acknowledged_exactly_at_its_deadline_is_left_to_audio_to_judge()
    {
        using var rig = StartTranslating(Limit);
        var released = rig.Hold();
        Synthesize(rig);

        rig.Clock.Advance(released + Ms(Limit) - rig.Clock.Now);
        rig.Acknowledge(1);
        Assert.Null(rig.Entry(1).Outcome);

        // The cable's next frame is already past the deadline, so Audio expires it.
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void The_delay_of_an_on_time_clip_counts_from_the_stamped_release()
    {
        using var rig = StartTranslating(Limit);
        var released = LateReleasedHold(rig);
        Synthesize(rig);

        rig.Advance(released + Ms(Limit - 30) - rig.Clock.Now);
        rig.Acknowledge(1);
        rig.Advance(Ms(500));

        var cable = rig.Cable!;
        var started = cable.InstantOfFrame(Array.FindIndex(cable.Handed, sample => sample != 0) / cable.Format.Channels);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(started - released, rig.Entry(1).Delay);
        Assert.Equal(Ms(Limit - 10), rig.Entry(1).Delay);
    }

    [Fact]
    public void An_open_mic_pause_counts_from_the_instant_the_pause_reaches_its_length()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig, pause: 201, maximum: 3000);
        var vowels = SpeechSamples.Vowels(12288);
        float[] signal = [.. new float[5120], .. vowels, .. new float[2048], .. vowels, .. new float[6144]];
        var origin = microphone.Feed(signal);
        rig.Advance(Ms(2260));
        var ended = origin.PlusFrames(34960, Rate);
        Assert.Equal(signal[5120..34960], rig.EndRecognize("phrase").Samples);
        rig.EndTranslate("translation");
        rig.EndSynthesize();

        AssertExpiresJustAfter(rig, 1, ended + Ms(Limit));
    }

    [Fact]
    public void An_open_mic_maximum_counts_from_the_cut()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig, pause: 201, maximum: 1000);
        var first = microphone.Feed(SpeechSamples.Vowels(2 * Rate));
        rig.Advance(Ms(1200));
        rig.EndRecognize("first");
        rig.EndTranslate("first translation");
        rig.EndSynthesize();

        AssertExpiresJustAfter(rig, 1, first + Ms(1032) + Ms(Limit));
    }

    [Fact]
    public void A_save_during_capture_governs_only_the_utterances_that_begin_after_it()
    {
        using var rig = StartTranslating(Limit);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(5000).IsSaved);
        rig.Advance(Ms(200));
        var firstReleased = rig.Clock.Now;
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        Synthesize(rig);
        AssertExpiresJustAfter(rig, 1, firstReleased + Ms(Limit));

        var secondReleased = rig.Hold();
        Synthesize(rig);
        AssertExpiresJustAfter(rig, 2, secondReleased + Ms(5000));
    }

    [Fact]
    public void Returning_to_none_lets_the_next_utterance_wait_without_limit()
    {
        using var rig = StartTranslating(Limit);
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(null).IsSaved);
        rig.Settle();
        rig.Hold();
        Synthesize(rig);

        rig.Clock.Advance(TimeSpan.FromMinutes(5));
        rig.Settle();
        Assert.Null(rig.Entry(1).Outcome);
    }

    [Fact]
    public void A_refused_replacement_leaves_the_saved_limit_governing_the_next_utterance()
    {
        using var folder = new ScratchFolder();
        using var rig = new DirectionsRig(folder.Path);
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(Limit).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        using (folder.DenyCreatingFiles())
        {
            Assert.Equal(SettingsOutcome.NotSaved, rig.Settings.SetOutgoingLagLimitMilliseconds(null).Outcome);
        }

        rig.Settle();
        Assert.Equal(Limit, SettingsStore.Open(folder.Path).Current.OutgoingLagLimitMilliseconds);
        var released = rig.Hold();
        Synthesize(rig);
        AssertExpiresJustAfter(rig, 1, released + Ms(Limit));
    }

    /// <summary>The entry is open at <paramref name="deadline"/> and Not voiced one tick later, with only the clock moving.</summary>
    private static void AssertExpiresJustAfter(DirectionsRig rig, int number, Instant deadline)
    {
        Assert.True(rig.Clock.Now < deadline);
        rig.Clock.Advance(deadline - rig.Clock.Now);
        rig.Settle();
        Assert.Null(rig.Entry(number).Outcome);

        rig.Clock.Advance(OneTick);
        rig.Settle();
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(number).Outcome);
    }

    /// <summary>A 300 ms hold whose release is reported 20 ms after it happened, once the blocks covering it were handled.</summary>
    private static Instant LateReleasedHold(DirectionsRig rig)
    {
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        var released = rig.Clock.Now;
        rig.Advance(Ms(20));
        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Release, released);
        rig.Settle();
        return released;
    }

    private static void Synthesize(DirectionsRig rig)
    {
        rig.EndRecognize("右を見て。");
        rig.EndTranslate("Look right.");
        rig.EndSynthesize();
    }

    private static DirectionsRig StartTranslating(int? limit)
    {
        var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(limit).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return rig;
    }

    private static StandInEndpoint StartOpenMic(DirectionsRig rig, int pause, int maximum)
    {
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pause).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(maximum).IsSaved);
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(Limit).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return microphone;
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
