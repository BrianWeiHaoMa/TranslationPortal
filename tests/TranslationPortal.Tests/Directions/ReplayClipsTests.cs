using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Replay (G11, G18): recent voiced entries' clips held in memory within 10 entries and 16 MB by entry number, played
/// again in the headphones only, never on the virtual microphone or into the recent conversation, beside live speech,
/// superseding only an earlier replay or a voice sample (the G6 entry; State, Everything else).
/// </summary>
public sealed class ReplayClipsTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void A_voiced_entry_replays_its_own_samples_in_the_headphones_only_and_asks_the_engine_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = StartTranslating(rig, monitor: 0.75);
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, Ms(200)));
        Assert.Equal([1], rig.Replay!.Available);
        var synthesized = rig.Given<SynthesizeGiven>().Count;
        var cable = rig.ClipFrames().Count;
        var conversation = (rig.View.RecentConversation.Count, rig.Contexts.Count);
        rig.Advance(Second);
        var heardBefore = HeardCount(headphones);

        Assert.True(Replay(rig, 1).Accepted);
        Assert.Equal(1, rig.Replay.Playing);
        rig.Advance(Ms(400));

        Assert.Null(rig.Replay.Playing);
        // Outgoing voice volume 0.5 × the clip's 0.4: the voice as voiced, not the monitor copy's 0.75 × 0.4.
        var replayed = Heard(headphones, heardBefore);
        Assert.Contains(replayed, sample => Math.Abs(sample - 0.2f) < 0.01f);
        // The resampler's ringing stays near 0.2; the monitor copy's 0.3 would stand apart.
        Assert.DoesNotContain(replayed, sample => sample > 0.27f);
        Assert.Equal(cable, rig.ClipFrames().Count);
        Assert.Equal(synthesized, rig.Given<SynthesizeGiven>().Count);
        Assert.Equal(conversation, (rig.View.RecentConversation.Count, rig.Contexts.Count));
        Assert.Equal([1], rig.Replay.Available);
    }

    [Fact]
    public void Only_entries_marked_voiced_are_held_and_a_test_is_held_like_a_call_utterance()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1);
        rig.Hold();
        rig.EndRecognize("二つ目");
        rig.FailStep<TranslateGiven>(FailureCause.EngineError, "The engine could not translate this.");
        rig.Hold();
        rig.EndRecognize("三つ目");
        rig.EndTranslate("Third");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, 2 * Second));
        rig.Hold();
        rig.EndRecognize("四つ目");
        rig.EndTranslate("Fourth");
        rig.EndSynthesize();
        rig.Advance(Ms(200));
        rig.Cancel();
        rig.Advance(Second);
        Assert.Equal(
            [UtteranceOutcome.Voiced, UtteranceOutcome.Failed, UtteranceOutcome.CutShort, UtteranceOutcome.NotVoiced],
            [rig.Entry(1).Outcome, rig.Entry(2).Outcome, rig.Entry(3).Outcome, rig.Entry(4).Outcome]);
        Assert.Equal([1], rig.Replay!.Available);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.WaitForView(view => view.HeadphoneTest.Active);
        VoiceHold(rig, "テスト", "Test", 5);

        Assert.True(rig.Entry(5).IsTest);
        Assert.Equal([1, 5], rig.Replay.Available);
    }

    [Fact]
    public void Entries_finishing_out_of_number_order_are_held_by_number_and_the_hotkey_takes_the_highest()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = StartTranslatingWithIncoming(rig);
        rig.Press(HotkeyAction.PushToTalk);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal(Direction.Incoming, rig.Entry(2).Direction);
        // The incoming entry, number 2, is voiced before the outgoing entry, number 1, finishes.
        rig.EndRecognize("Friend");
        rig.EndTranslate("友達");
        rig.EndSynthesize(DirectionsRig.ClipAt(-0.4f, Ms(200)));
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, Ms(200)));
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([1, 2], rig.Replay!.Available);
        var before = HeardCount(headphones);

        rig.Press(HotkeyAction.Replay);
        Assert.Equal(2, rig.Replay.Playing);
        rig.Release(HotkeyAction.Replay);
        Assert.Equal(2, rig.Replay.Playing);
        rig.Advance(Ms(400));

        // The incoming entry replays at the incoming voice volume (0.5 × -0.4), never the outgoing one's samples.
        var replayed = Heard(headphones, before);
        Assert.Contains(replayed, sample => Math.Abs(sample + 0.2f) < 0.01f);
        Assert.DoesNotContain(replayed, sample => Math.Abs(sample - 0.2f) < 0.01f);
    }

    [Fact]
    public void The_store_holds_ten_entries_within_sixteen_megabytes_dropping_the_lowest_number_first()
    {
        var store = new ReplayClips();
        foreach (var number in new[] { 12, 3, 5, 1, 7, 9, 2, 11, 4, 6, 8 })
        {
            store.Offer(Voiced(number), new SynthesizedClip(new float[10], 24_000));
        }

        Assert.Equal([2, 3, 4, 5, 6, 7, 8, 9, 11, 12], store.Numbers);
        Assert.Equal(12, store.Latest);
        // An entry lower than every one held while full is dropped at once; a higher one drops the lowest.
        store.Offer(Voiced(1), new SynthesizedClip(new float[10], 24_000));
        Assert.Equal([2, 3, 4, 5, 6, 7, 8, 9, 11, 12], store.Numbers);
        store.Offer(Voiced(10), new SynthesizedClip(new float[10], 24_000));
        Assert.Equal([3, 4, 5, 6, 7, 8, 9, 10, 11, 12], store.Numbers);

        var bytes = new ReplayClips();
        var third = (int)(ReplayClips.MaxSamples / 3) + 1;
        bytes.Offer(Voiced(1), new SynthesizedClip(new float[third], 24_000));
        bytes.Offer(Voiced(2), new SynthesizedClip(new float[third], 24_000));
        bytes.Offer(Voiced(3), new SynthesizedClip(new float[third], 24_000));
        Assert.Equal([2, 3], bytes.Numbers);
        bytes.Offer(Voiced(4), new SynthesizedClip(new float[ReplayClips.MaxSamples + 1], 24_000));
        Assert.Equal([2, 3], bytes.Numbers);
        bytes.Offer(Voiced(5), new SynthesizedClip(new float[ReplayClips.MaxSamples], 24_000));
        Assert.Equal([5], bytes.Numbers);
        Assert.Equal(4_194_304, ReplayClips.MaxSamples);
    }

    [Fact]
    public void Clearing_the_transcript_drops_its_entries_and_stops_one_of_them_replaying()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, Ms(200)));
        Assert.True(Replay(rig, 1).Accepted);

        Assert.True(Settled(rig, new Intent(Intent.ClearTranscriptName, new Dictionary<string, string>())).Accepted);

        Assert.Equal(new ReplayState([], null), rig.Replay);
        Assert.False(Replay(rig, 1).Accepted);
        rig.Advance(Ms(400));
        Assert.Equal(new ReplayState([], null), rig.Replay);
    }

    [Fact]
    public void A_replay_mixes_beside_live_incoming_speech_without_changing_its_outcome_in_either_order()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = StartTranslatingWithIncoming(rig);
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, 2 * Second));
        rig.Advance(2 * Second);

        // Incoming first, then a replay over it.
        FeedIncoming(rig, app, 2, DirectionsRig.ClipAt(-0.4f, 2 * Second));
        rig.Advance(Ms(300));
        Assert.True(Replay(rig, 1).Accepted);
        rig.Advance(3 * Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);

        // A replay first, then incoming voicing begins under it.
        Assert.True(Replay(rig, 1).Accepted);
        FeedIncoming(rig, app, 3, DirectionsRig.ClipAt(-0.3f, Ms(300)));
        Assert.Equal(1, rig.Replay!.Playing);
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.Equal([1, 2, 3], rig.Replay.Available);
    }

    [Fact]
    public void Replays_and_samples_supersede_each_other_and_a_stale_end_changes_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, 2 * Second));
        rig.Advance(2 * Second);
        VoiceHold(rig, "二つ目", "Second", 2, DirectionsRig.ClipAt(0.3f, 2 * Second));
        rig.Advance(2 * Second);

        Assert.True(Replay(rig, 1).Accepted);
        Assert.True(Replay(rig, 2).Accepted);
        rig.Advance(Ms(100));
        // The first replay's stop arrives after the second began: the second still plays.
        Assert.Equal(2, rig.Replay!.Playing);

        // The playing entry's own Stop stops it, and a stop arriving after its replay ended starts nothing; a refused
        // request leaves a replay alone.
        Assert.True(Stop(rig, 2).Accepted);
        Assert.Null(rig.Replay.Playing);
        Assert.True(Stop(rig, 2).Accepted);
        Assert.Null(rig.Replay.Playing);
        Assert.True(Replay(rig, 2).Accepted);
        Assert.True(Stop(rig, 1).Accepted);
        Assert.False(Settled(rig, new Intent(Intent.ReplayEntryName, new Dictionary<string, string> { ["number"] = "02" })).Accepted);
        Assert.False(Settled(rig, new Intent(Intent.ReplayEntryName, new Dictionary<string, string> { ["number"] = "2", ["stop"] = "false" })).Accepted);
        Assert.False(Replay(rig, 7).Accepted);
        Assert.False(Settled(rig, new Intent(Intent.ReplayEntryName, new Dictionary<string, string>())).Accepted);
        Assert.Equal(2, rig.Replay.Playing);

        // A sample stops the replay.
        Assert.True(Sample(rig).Accepted);
        Assert.Null(rig.Replay.Playing);
        rig.EndSynthesize();
        rig.Settle();
        Assert.True(rig.View.Voices.Sample!.Playing);

        // A replay stops a playing sample, and one still being synthesized never plays.
        Assert.True(Replay(rig, 1).Accepted);
        Assert.Null(rig.View.Voices.Sample);
        Assert.True(Sample(rig).Accepted);
        Assert.True(Replay(rig, 2).Accepted);
        rig.EndSynthesize();
        rig.Settle();
        Assert.Null(rig.View.Voices.Sample);
        Assert.Equal(2, rig.Replay.Playing);
    }

    [Fact]
    public void The_hotkey_restarts_the_latest_from_its_start_and_does_nothing_with_nothing_held()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = StartTranslating(rig);
        rig.Press(HotkeyAction.Replay);
        Assert.Equal(new ReplayState([], null), rig.Replay ?? new ReplayState([], null));
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, Ms(300)));
        VoiceHold(rig, "二つ目", "Second", 2, DirectionsRig.ClipAt(0.3f, Ms(300)));
        rig.Advance(Second);

        rig.Press(HotkeyAction.Replay);
        rig.Advance(Ms(200));
        var before = HeardCount(headphones);
        rig.Press(HotkeyAction.Replay);
        rig.Advance(Ms(250));

        // Played from its start again: more than the 100 ms the first press had left.
        Assert.Equal(2, rig.Replay!.Playing);
        Assert.True(Heard(headphones, before).Count(sample => Math.Abs(sample - 0.15f) < 0.01f) > Ms(150).TotalSeconds * headphones.Format.SampleRate);
    }

    [Fact]
    public void Replay_needs_the_headphones_ends_when_they_go_and_works_again_once_they_return()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, 2 * Second));
        rig.Advance(2 * Second);
        Assert.True(Replay(rig, 1).Accepted);

        headphones.Remove();
        rig.Advance(Ms(100));

        Assert.Null(rig.Replay!.Playing);
        Assert.False(Replay(rig, 1).Accepted);
        rig.Press(HotkeyAction.Replay);
        Assert.Null(rig.Replay.Playing);
        headphones.Return();
        rig.Advance(Ms(100));
        Assert.True(Replay(rig, 1).Accepted);
        Assert.Equal(1, rig.Replay.Playing);
    }

    [Fact]
    public async Task Quit_stops_a_replay()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1, DirectionsRig.ClipAt(0.4f, 2 * Second));
        rig.Advance(2 * Second);
        Assert.True(Replay(rig, 1).Accepted);

        await rig.Directions.ShutDown().WaitAsync(EventWait.Limit);
        rig.Settle();

        Assert.Null(rig.Replay!.Playing);
    }

    [Fact]
    public void A_page_that_loads_is_sent_the_replay_state_again()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1);
        var sent = rig.Replays.Count;

        rig.Directions.HandPageLoaded(1);
        rig.Settle();

        Assert.Equal(sent + 1, rig.Replays.Count);
        Assert.Equal([1], rig.Replay!.Available);
    }

    private static TranscriptEntry Voiced(int number) =>
        new(number, 1, Direction.Outgoing, "x", "x", UtteranceOutcome.Voiced, null);

    private static IntentAnswer Replay(DirectionsRig rig, int number) =>
        Settled(rig, new Intent(Intent.ReplayEntryName, new Dictionary<string, string> { ["number"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture) }));

    private static IntentAnswer Stop(DirectionsRig rig, int number) =>
        Settled(rig, new Intent(Intent.ReplayEntryName, new Dictionary<string, string> { ["number"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture), ["stop"] = "true" }));

    private static IntentAnswer Sample(DirectionsRig rig) => Settled(rig, new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
    {
        ["engine"] = "local",
        ["language"] = "en",
        ["voice"] = "en-voice-2",
    }));

    // The answer comes before the event's end, where the replay state is sent.
    private static IntentAnswer Settled(DirectionsRig rig, Intent intent)
    {
        var answer = rig.Ask(intent);
        rig.Settle();
        return answer;
    }

    private static StandInEndpoint StartTranslating(DirectionsRig rig, double monitor = 0)
    {
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null, monitor);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return headphones;
    }

    private static (StandInProcess App, StandInEndpoint Headphones) StartTranslatingWithIncoming(DirectionsRig rig)
    {
        rig.MakeEverythingPresent();
        var ready = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetIncomingVoiceVolume(0.5).IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        return ready;
    }

    private static void FeedIncoming(DirectionsRig rig, StandInProcess app, int number, SynthesizedClip clip)
    {
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal(Direction.Incoming, rig.Entry(number).Direction);
        rig.EndRecognize("Friend " + number);
        rig.EndTranslate("友達 " + number);
        rig.EndSynthesize(clip);
        rig.Advance(Ms(100));
    }

    private static void VoiceHold(DirectionsRig rig, string recognized, string translated, int number, SynthesizedClip? clip = null)
    {
        rig.Hold();
        rig.EndRecognize(recognized);
        rig.EndTranslate(translated);
        rig.EndSynthesize(clip);
        rig.Advance(Ms(500) + (clip is null ? TimeSpan.Zero : TimeSpan.FromSeconds((double)clip.Samples.Length / clip.SampleRate)));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(number).Outcome);
    }

    private static int HeardCount(StandInEndpoint headphones) => Signals.Channel(headphones.HandedToEveryStream, 2, 0).Count();

    private static List<float> Heard(StandInEndpoint headphones, int from) =>
        [.. Signals.Channel(headphones.HandedToEveryStream, 2, 0).Skip(from).Where(sample => sample != 0)];

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
