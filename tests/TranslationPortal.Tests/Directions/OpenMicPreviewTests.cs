using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The open mic timing meter on Settings → Outgoing (G9, G10): showing it opens no microphone (G14); Test timing runs
/// only while the outgoing direction rests in off (G6), on a capture of its own that closes the moment the test ends;
/// the test makes no utterance (no gain, engine, transcript, or recent conversation; R1); its cuts are the speech
/// detector's own, at the choices saved when each frame was captured; and while open mic runs, the meter shows that
/// route's detector instead of starting another.
/// </summary>
public sealed class OpenMicPreviewTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly float[] Speech = Scaled(SpeechSamples.Vowels(2 * Rate), 0.03f);

    // The real detector hears these quiet vowels as speech at High only (OpenMicSensitivityTests).
    private static readonly float[] Quiet = Scaled(SpeechSamples.Vowels(Rate * 23 / 10), 0.01f);

    [Fact]
    public void Showing_the_meter_opens_no_microphone_until_test_timing_is_accepted_in_off()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);

        ShowMeter(rig, 1);
        rig.Advance(Ms(500));
        Assert.Empty(microphone.Streams);
        Assert.Equal(new OpenMicPreviewView(OpenMicPreviewState.Available, null, null), rig.View.OpenMicPreview);
        Assert.Empty(rig.OpenMicMeterReadings);

        Assert.True(TestTiming(rig, 1, on: true).Accepted);
        Assert.True(microphone.Stream!.IsRunning);
        Assert.Equal(new OpenMicPreviewView(OpenMicPreviewState.Testing, 1, null), rig.View.OpenMicPreview);
    }

    [Theory]
    [InlineData("visit=1")]
    [InlineData("on=true")]
    [InlineData("on=yes,visit=1")]
    [InlineData("on=true,visit=0")]
    [InlineData("on=true,visit=-1")]
    [InlineData("on=true,visit=one")]
    [InlineData("on=true,visit=1,extra=1")]
    public void A_request_that_cannot_be_read_is_refused_and_opens_nothing(string arguments)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ShowMeter(rig, 1);

        var answer = rig.Ask(new Intent(DirectionsPart.OpenMicPreviewIntentName, arguments.Split(',')
            .Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1])));

        Assert.False(answer.Accepted);
        Assert.Empty(microphone.Streams);
    }

    [Fact]
    public void A_start_for_a_visit_no_longer_shown_is_refused_and_a_stale_stop_leaves_the_newer_test_running()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.False(TestTiming(rig, 1, on: true).Accepted);
        ShowMeter(rig, 2);
        Assert.False(TestTiming(rig, 1, on: true).Accepted);
        Assert.Empty(microphone.Streams);

        Assert.True(TestTiming(rig, 2, on: true).Accepted);
        Assert.True(TestTiming(rig, 1, on: false).Accepted);
        Assert.True(microphone.Stream!.IsRunning);
        Assert.Equal(2, rig.View.OpenMicPreview.Visit);
    }

    [Fact]
    public void Test_timing_is_refused_in_pass_through_and_while_push_to_talk_translates_tests_or_prepares()
    {
        using var rig = new DirectionsRig(withCable: true);
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        ShowMeter(rig, 1);

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        AssertRefused(rig, OpenMicPreviewState.PassThrough);

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        AssertRefused(rig, OpenMicPreviewState.Busy);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        AssertRefused(rig, OpenMicPreviewState.Busy);
        Assert.True(rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>())).Accepted);

        var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.WaitForView(view => view.RoutePreparing);
        AssertRefused(rig, OpenMicPreviewState.Busy);
        preparation.Finish();
    }

    [Fact]
    public void Without_a_microphone_test_timing_is_refused()
    {
        using var rig = new DirectionsRig();
        rig.SelectNewProfile();
        ShowMeter(rig, 1);

        AssertRefused(rig, OpenMicPreviewState.NoMicrophone);
    }

    [Fact]
    public void A_microphone_that_failed_to_open_is_tried_anew_by_the_next_test()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ShowMeter(rig, 1);
        microphone.RefusesToOpen = true;

        var refused = TestTiming(rig, 1, on: true);
        Assert.False(refused.Accepted);
        Assert.Equal("The microphone could not be opened.", rig.View.OpenMicPreview.Failure);
        Assert.Equal(OpenMicPreviewState.Available, rig.View.OpenMicPreview.State);
        Assert.All(microphone.Streams, stream => Assert.True(stream.IsDisposed));

        microphone.RefusesToOpen = false;
        Assert.True(TestTiming(rig, 1, on: true).Accepted);
        Assert.True(microphone.Stream!.IsRunning);
        Assert.Null(rig.View.OpenMicPreview.Failure);
    }

    [Fact]
    public void Leaving_resting_off_hiding_or_reloading_clears_a_prior_test_failure()
    {
        using var rig = new DirectionsRig(withCable: true);
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        ShowMeter(rig, 1);

        microphone.RefusesToOpen = true;
        Assert.False(TestTiming(rig, 1, on: true).Accepted);
        Assert.NotNull(rig.View.OpenMicPreview.Failure);
        var beforeHide = rig.Views.Count;
        rig.ShowWindow(false);
        Assert.All(rig.Views.Skip(beforeHide), view => Assert.Null(view.OpenMicPreview.Failure));

        rig.ShowWindow(true);
        Assert.False(TestTiming(rig, 1, on: true).Accepted);
        Assert.NotNull(rig.View.OpenMicPreview.Failure);
        var beforeReload = rig.Views.Count;
        rig.Directions.HandPageLoaded(2);
        rig.Settle();
        Assert.All(rig.Views.Skip(beforeReload), view => Assert.Null(view.OpenMicPreview.Failure));

        // Direct Off -> Pass-through emits no intermediate view carrying the stale failure.
        ShowMeter(rig, 1);
        Assert.False(TestTiming(rig, 1, on: true).Accepted);
        Assert.NotNull(rig.View.OpenMicPreview.Failure);
        microphone.RefusesToOpen = false;
        var beforePassThrough = rig.Views.Count;
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Settle();
        Assert.Equal(OpenMicPreviewState.PassThrough, rig.View.OpenMicPreview.State);
        Assert.All(rig.Views.Skip(beforePassThrough), view => Assert.Null(view.OpenMicPreview.Failure));

        // Direct Off -> Translating from a fresh failure emits no stale failure either, including while preparing.
        // Start the rest off the call-app poll's 500 ms beat (see Audio_s_chooser_keeps_the_capture_after_the_test_ends_and_closes_it_after_its_rest).
        rig.Advance(TimeSpan.FromMilliseconds(250));
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        // The answer comes before Directions notes that the capture's demand ended: the rest is counted from then.
        rig.Settle();
        rig.Advance(TimeSpan.FromSeconds(10));
        microphone.RefusesToOpen = true;
        Assert.False(TestTiming(rig, 1, on: true).Accepted);
        Assert.NotNull(rig.View.OpenMicPreview.Failure);
        microphone.RefusesToOpen = false;
        var beforeTranslating = rig.Views.Count;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Settle();
        Assert.Equal(OpenMicPreviewState.Live, rig.View.OpenMicPreview.State);
        Assert.All(rig.Views.Skip(beforeTranslating), view => Assert.Null(view.OpenMicPreview.Failure));

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        rig.Settle();
        Assert.Equal(OpenMicPreviewState.Available, rig.View.OpenMicPreview.State);
        Assert.Null(rig.View.OpenMicPreview.Failure);
    }

    public static TheoryData<string> Endings() =>
    [
        "stop", "leaving the view", "another visit", "hiding the window", "the page going away", "the page loading again",
        "losing the microphone", "quitting",
    ];

    [Theory]
    [MemberData(nameof(Endings))]
    public async Task Each_end_of_the_test_closes_its_capture_at_once(string ending)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ShowMeter(rig, 1);
        Assert.True(TestTiming(rig, 1, on: true).Accepted);
        var stream = microphone.Stream!;

        switch (ending)
        {
            case "stop":
                Assert.True(TestTiming(rig, 1, on: false).Accepted);
                break;
            case "leaving the view":
                ShowMeter(rig, null);
                break;
            case "another visit":
                ShowMeter(rig, 2);
                break;
            case "hiding the window":
                rig.ShowWindow(false);
                break;
            case "the page going away":
                rig.Directions.HandPageUnavailable(2);
                rig.Settle();
                break;
            case "the page loading again":
                var viewsBefore = rig.Views.Count;
                rig.Directions.HandPageLoaded(2);
                rig.Settle();
                Assert.All(rig.Views.Skip(viewsBefore), view => Assert.NotEqual(OpenMicPreviewState.Testing, view.OpenMicPreview.State));
                break;
            case "losing the microphone":
                microphone.Remove();
                rig.Settle();
                break;
            case "quitting":
                await rig.Directions.ShutDown();
                rig.Settle();
                break;
        }

        Assert.True(stream.IsDisposed);
        Assert.Null(rig.View.OpenMicPreview.Visit);
        Assert.Equal(ending == "losing the microphone" ? "The microphone went missing." : null, rig.View.OpenMicPreview.Failure);
    }

    [Fact]
    public void Starting_a_route_ends_the_test_and_keeps_the_capture_the_route_needs()
    {
        using var rig = new DirectionsRig(withCable: true);
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ShowMeter(rig, 1);
        Assert.True(TestTiming(rig, 1, on: true).Accepted);

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        Assert.Null(rig.View.OpenMicPreview.Visit);
        Assert.True(Assert.Single(microphone.Streams).IsRunning);
    }

    [Fact]
    public void Audio_s_chooser_keeps_the_capture_after_the_test_ends_and_closes_it_after_its_rest()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ShowMeter(rig, 1);
        Assert.True(TestTiming(rig, 1, on: true).Accepted);
        rig.ShowMicrophoneChooser(1);

        Assert.True(TestTiming(rig, 1, on: false).Accepted);
        Assert.True(microphone.Stream!.IsRunning);
        // Off the call-app poll's 500 ms beat: the stand-in edge fires that poll under its own lock, which a close
        // falling due in the same step would wait on while holding Audio's.
        rig.Advance(TimeSpan.FromMilliseconds(250));
        rig.ShowMicrophoneChooser(null);
        rig.Advance(TimeSpan.FromSeconds(9));
        Assert.True(microphone.Stream.IsRunning);
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.True(microphone.Stream.IsDisposed);
    }

    [Fact]
    public void The_test_shows_speech_its_pause_and_the_cut_without_any_utterance()
    {
        using var rig = new DirectionsRig(withCable: true);
        var microphone = StartTest(rig, pause: 600, maximum: 10_000);

        microphone.Feed([.. Speech, .. new float[Rate]]);
        AdvanceInSteps(rig, Ms(3000));

        var readings = rig.OpenMicMeterReadings;
        Assert.All(readings, reading => Assert.False(reading.Live));
        Assert.Contains(readings, reading => reading.Phase == OpenMicMeterPhase.Speaking);
        var pauses = readings.Where(reading => reading.Phase == OpenMicMeterPhase.Pause).ToList();
        Assert.NotEmpty(pauses);
        Assert.All(pauses, reading => Assert.Equal(600, reading.PauseLengthMilliseconds));
        Assert.True(pauses.Max(reading => reading.PauseMilliseconds) > 300);
        // The end goes out at once, with the meter back to listening.
        var ended = readings.First(reading => reading.Ends == 1);
        Assert.Equal(OpenMicMeterPhase.Listening, ended.Phase);
        Assert.Equal(SpeechCut.Pause, ended.LastCut);
        Assert.InRange(ended.LastLengthMilliseconds, 1500, 3000);
        Assert.Equal(1, readings[^1].Ends);
        Assert.True(readings.Where(reading => reading.Phase == OpenMicMeterPhase.Speaking).Max(reading => reading.Peak) > 0.001f);
        Assert.Equal(0f, readings[^1].Peak);

        AssertNoUtterance(rig);
    }

    [Fact]
    public void Speech_past_the_maximum_shows_a_cut_by_the_maximum()
    {
        using var rig = new DirectionsRig(withCable: true);
        var microphone = StartTest(rig, pause: 2000, maximum: 1000);

        microphone.Feed([.. Speech, .. new float[Rate / 2]]);
        AdvanceInSteps(rig, Ms(2500));

        var first = rig.OpenMicMeterReadings.First(reading => reading.Ends == 1);
        Assert.Equal(SpeechCut.Maximum, first.LastCut);
        Assert.Equal(1000, first.LastLengthMilliseconds);
        Assert.Contains(rig.OpenMicMeterReadings, reading => reading.Phase == OpenMicMeterPhase.Speaking && reading.SpeechMilliseconds >= 900);
        AssertNoUtterance(rig);
    }

    // Each run starts the test fresh, so the detector's running state cannot make the difference.
    [Theory]
    [InlineData(OpenMicSensitivity.Normal, false)]
    [InlineData(OpenMicSensitivity.High, true)]
    public void The_test_judges_its_frames_at_the_saved_sensitivity(OpenMicSensitivity sensitivity, bool hearsQuiet)
    {
        using var rig = new DirectionsRig();
        var microphone = StartTest(rig, pause: 300, maximum: 10_000, sensitivity);

        microphone.Feed([.. Quiet, .. new float[Rate / 2]]);
        AdvanceInSteps(rig, Ms(2900));

        Assert.Equal(hearsQuiet, rig.OpenMicMeterReadings.Any(reading => reading.Phase == OpenMicMeterPhase.Speaking));
    }

    [Fact]
    public void A_pause_length_saved_during_speech_applies_from_the_next_utterance()
    {
        using var rig = new DirectionsRig();
        var microphone = StartTest(rig, pause: 400, maximum: 10_000);

        microphone.Feed([.. Speech, .. new float[Rate], .. Speech, .. new float[3 * Rate]]);
        AdvanceInSteps(rig, Ms(1000));
        Assert.Equal(OpenMicMeterPhase.Speaking, rig.OpenMicMeterReadings[^1].Phase);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(1500).IsSaved);
        rig.Settle();
        AdvanceInSteps(rig, Ms(7000));

        var pauses = rig.OpenMicMeterReadings.Where(reading => reading.Phase == OpenMicMeterPhase.Pause).ToList();
        Assert.Equal([400, 1500], pauses.Select(reading => reading.PauseLengthMilliseconds).Distinct());
        Assert.Equal(2, rig.OpenMicMeterReadings[^1].Ends);
    }

    [Fact]
    public void Steady_readings_come_at_most_once_per_forty_milliseconds()
    {
        using var rig = new DirectionsRig();
        var microphone = StartTest(rig, pause: 5000, maximum: 60_000);

        microphone.Feed(Scaled(SpeechSamples.Vowels(3 * Rate), 0.03f));
        AdvanceInSteps(rig, Ms(3000));

        var readings = rig.OpenMicMeterReadings;
        var changes = readings.Zip(readings.Skip(1)).Count(pair => pair.First.Phase != pair.Second.Phase);
        Assert.InRange(readings.Count, 10, 3000 / 40 + changes + 2);
    }

    [Fact]
    public void While_open_mic_translates_the_meter_shows_the_routes_own_cuts_and_offers_no_second_test()
    {
        using var rig = new DirectionsRig(withCable: true) { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(500).IsSaved);
        rig.Settle();
        ShowMeter(rig, 1);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(OpenMicPreviewState.Live, rig.View.OpenMicPreview.State);
        Assert.False(TestTiming(rig, 1, on: true).Accepted);

        microphone.Feed([.. Speech, .. new float[Rate], .. Speech, .. new float[Rate]]);
        AdvanceInSteps(rig, Ms(6500));

        var utterances = rig.Entries.Select(entry => entry.Number).Distinct().Count();
        Assert.Equal(2, utterances);
        Assert.All(rig.OpenMicMeterReadings, reading => Assert.True(reading.Live));
        Assert.Equal(utterances, rig.OpenMicMeterReadings[^1].Ends);
        Assert.Equal(SpeechCut.Pause, rig.OpenMicMeterReadings[^1].LastCut);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.Equal(OpenMicPreviewState.Available, rig.View.OpenMicPreview.State);
        Assert.Null(rig.View.OpenMicPreview.Visit);
    }

    [Fact]
    public void Leaving_the_meter_stops_live_readings()
    {
        using var rig = new DirectionsRig(withCable: true) { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        microphone.Feed([.. Speech, .. new float[Rate]]);
        AdvanceInSteps(rig, Ms(3000));

        Assert.Empty(rig.OpenMicMeterReadings);
    }

    [Fact]
    public void A_pause_reaching_its_length_at_the_maximum_ends_by_the_pause()
    {
        var ends = new List<SpeechEnded>();
        // Frames of 32 ms: 31 frames of speech, then quiet whose 16-frame pause ends exactly at the 47-frame maximum.
        var boundaries = new SpeechBoundaries(Ms(16 * 32), Ms(47 * 32));
        var at = new Instant(0);
        at = Take(boundaries, at, Ms(31 * 32), speech: true, ends);
        at = Take(boundaries, at, Ms(32 * 32), speech: false, ends);

        var ended = Assert.Single(ends);
        Assert.Equal(SpeechCut.Pause, ended.Cut);
        Assert.Equal(new Instant(0) + Ms(47 * 32), ended.At);
        Assert.Null(boundaries.Progress.Begun);
    }

    [Fact]
    public void A_maximum_reached_in_a_pause_shows_one_end_and_no_utterance_until_speech_resumes()
    {
        var ends = new List<SpeechEnded>();
        var boundaries = new SpeechBoundaries(Ms(800), Ms(1000));
        var at = new Instant(0);
        at = Take(boundaries, at, Ms(700), speech: true, ends);
        at = Take(boundaries, at, Ms(400), speech: false, ends);

        var ended = Assert.Single(ends);
        Assert.Equal(SpeechCut.Maximum, ended.Cut);
        Assert.Null(boundaries.Progress.Begun);
        Take(boundaries, at, Ms(1000), speech: false, ends);
        Assert.Single(ends);
        Assert.Null(boundaries.Progress.Begun);
    }

    private static Instant Take(SpeechBoundaries boundaries, Instant at, TimeSpan length, bool speech, List<SpeechEnded> ends)
    {
        const int frame = 512;
        var frames = (int)(length.TotalSeconds * Rate) / frame;
        for (var index = 0; index < frames; index++)
        {
            Assert.Null(boundaries.Take(new CapturedBlock(new float[frame], at), speech, boundary =>
            {
                if (boundary is SpeechEnded ended)
                {
                    ends.Add(ended);
                }

                return true;
            }));
            at = at.PlusFrames(frame, Rate);
        }

        return at;
    }

    private static StandInEndpoint StartTest(
        DirectionsRig rig, int pause, int maximum, OpenMicSensitivity sensitivity = OpenMicSensitivity.Normal)
    {
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOpenMicSensitivity(sensitivity).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pause).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(maximum).IsSaved);
        rig.Settle();
        ShowMeter(rig, 1);
        Assert.True(TestTiming(rig, 1, on: true).Accepted);
        return microphone;
    }

    private static void AssertNoUtterance(DirectionsRig rig)
    {
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Equal(0, rig.View.RecentConversation.Count);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.All(rig.Cable?.HandedToEveryStream ?? [], sample => Assert.Equal(0f, sample));
    }

    private static void AssertRefused(DirectionsRig rig, OpenMicPreviewState state)
    {
        Assert.Equal(state, rig.View.OpenMicPreview.State);
        var answer = TestTiming(rig, 1, on: true);
        Assert.False(answer.Accepted);
        Assert.False(string.IsNullOrEmpty(answer.Reason));
        Assert.Null(rig.View.OpenMicPreview.Visit);
    }

    // The page shows the meter in visit number visit, or no longer shows it.
    private static void ShowMeter(DirectionsRig rig, int? visit)
    {
        rig.Directions.HandOpenMicMeter(visit);
        rig.Settle();
    }

    // Each answer is given inside its event: settling lets the work after every event (capture to demand) finish too.
    private static IntentAnswer TestTiming(DirectionsRig rig, int visit, bool on)
    {
        var answer = rig.Ask(new Intent(DirectionsPart.OpenMicPreviewIntentName, new Dictionary<string, string>
        {
            ["on"] = on ? "true" : "false",
            ["visit"] = visit.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }));
        rig.Settle();
        return answer;
    }

    private static void AdvanceInSteps(DirectionsRig rig, TimeSpan span)
    {
        for (var done = TimeSpan.Zero; done < span; done += Ms(10))
        {
            rig.Advance(Ms(10));
        }
    }

    private static float[] Scaled(float[] samples, float gain) => [.. samples.Select(sample => sample * gain)];

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
