using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>What the open mic timing meter can show now, as the window says it.</summary>
public enum OpenMicPreviewState
{
    /// <summary>The outgoing direction rests in off with a microphone: Test timing can start.</summary>
    Available,

    /// <summary>Test timing runs for the visit the view names.</summary>
    Testing,

    /// <summary>Open mic is in effect, translating or in a headphone test: the meter shows its utterances.</summary>
    Live,

    /// <summary>The call hears the microphone (G6): nothing is offered to speak into.</summary>
    PassThrough,

    /// <summary>Push-to-talk translating or testing, or a route being prepared.</summary>
    Busy,

    /// <summary>No chosen microphone is present (G21).</summary>
    NoMicrophone,
}

/// <summary>The meter's state in the view: what it can show, the page visit whose test runs, and why the last test stopped by itself.</summary>
public sealed record OpenMicPreviewView(OpenMicPreviewState State, int? Visit, string? Failure)
{
    internal int? FailureVisit { get; init; }
    internal long FailurePage { get; init; }
}

public enum OpenMicMeterPhase
{
    Listening,
    Speaking,
    Pause,
    Failed,
}

/// <summary>
/// One reading of the open mic timing meter for one page and visit, numbers and a phase only (N3): how long the
/// utterance under way has lasted and its maximum, how long its pause has lasted and the pause length that ends it, how
/// the latest utterance ended and its length, how many have ended this visit, and the microphone's peak since the last reading.
/// </summary>
public sealed record OpenMicMeterReading(
    long PageGeneration, int Visit, bool Live, OpenMicMeterPhase Phase, int SpeechMilliseconds, int MaximumMilliseconds,
    int PauseMilliseconds, int PauseLengthMilliseconds, int Ends, SpeechCut? LastCut, int LastLengthMilliseconds, float Peak);

/// <summary>
/// The open mic timing meter on Settings → Outgoing (G9, G10): while the page shows it, it mirrors the open mic route's
/// own detector, or, after the user's Test timing in off, runs one detector of its own over a capture opened for it
/// alone. The test makes no utterance: it sets no gain, calls no engine, and changes neither the transcript nor the
/// recent conversation (R1). Its capture closes as soon as it ends, without the rest other demands get.
/// </summary>
public sealed partial class DirectionsPart
{
    internal const string OpenMicPreviewIntentName = "open-mic-preview";
    private static readonly TimeSpan OpenMicMeterInterval = TimeSpan.FromMilliseconds(40);

    // The saved timing and sensitivity at each capture instant of the test, as OutgoingStamps holds them for routes.
    private readonly OutgoingStamps previewStamps = new();
    private int? openMicMeterVisit;
    private int? previewVisit;
    private string? previewFailure;
    private SpeechDetector? previewDetector;
    private Instant previewSince;
    private long? previewStream;
    private OpenMicMeterReading? meterSent;
    private Instant nextOpenMicMeter;
    private float openMicMeterPeak;
    private int openMicMeterEnds;
    private SpeechEnded? openMicMeterLastEnd;

    private bool OpenMicMeterShown => openMicMeterVisit is not null && meterPageAvailable && windowVisible && !shuttingDown;

    private bool OpenMicPreviewDemanded => previewVisit is not null;

    private bool OutgoingRestsInOff => mode == OutgoingMode.Off && !HeadphoneTestActive
        && preparingRoute is not { TranslatingRequested: true } and not { TestRequested: true };

    private OpenMicPreviewView OpenMicPreviewForView()
    {
        var state = OpenMicPreviewStateNow();
        var failure = state == OpenMicPreviewState.Available && OpenMicMeterShown ? previewFailure : null;
        return new(
            state,
            state == OpenMicPreviewState.Testing ? previewVisit : null,
            failure)
        {
            FailureVisit = failure is null ? null : openMicMeterVisit,
            FailurePage = failure is null ? 0 : meterPageGeneration,
        };
    }

    private OpenMicPreviewState OpenMicPreviewStateNow()
    {
        if (OpenMicEffective)
        {
            return OpenMicPreviewState.Live;
        }

        if (mode == OutgoingMode.PassThrough)
        {
            return OpenMicPreviewState.PassThrough;
        }

        if (!OutgoingRestsInOff)
        {
            return OpenMicPreviewState.Busy;
        }

        // A chosen microphone whose last stream failed is tried anew by Test timing, as a switch tries it (Presence).
        if (microphone is null)
        {
            return OpenMicPreviewState.NoMicrophone;
        }

        return previewVisit is not null && OpenMicMeterShown && openMicMeterVisit == previewVisit
            ? OpenMicPreviewState.Testing : OpenMicPreviewState.Available;
    }

    private IntentAnswer? OpenMicMeterIntent(Intent intent) =>
        intent.Name == OpenMicPreviewIntentName ? TestOpenMicTiming(intent) : null;

    /// <summary>
    /// The page's visit of Settings → Outgoing while it shows the meter uncovered, or null, from any thread, as Audio's
    /// chooser reports its visit: leaving ends the visit's test (after this event, <see cref="KeepOpenMicPreviewToState"/>).
    /// </summary>
    internal void HandOpenMicMeter(int? visit) => thread.Post(() =>
    {
        if (visit != openMicMeterVisit)
        {
            openMicMeterVisit = visit;
            previewFailure = null;
            ResetOpenMicMeterReading();
            Publish();
        }
    });

    private IntentAnswer TestOpenMicTiming(Intent intent)
    {
        if (intent.Arguments.Count != 2 || !intent.Arguments.TryGetValue("visit", out var text) || !TryVisit(text, out var visit)
            || !intent.Arguments.TryGetValue("on", out var on) || on is not ("true" or "false"))
        {
            return IntentAnswer.No("Test timing's request could not be read.");
        }

        if (on == "false")
        {
            // A stop from an earlier visit leaves a later test running.
            if (previewVisit == visit)
            {
                StopOpenMicPreview(null);
                Publish();
            }

            return IntentAnswer.Yes;
        }

        if (!OpenMicMeterShown || openMicMeterVisit != visit)
        {
            return IntentAnswer.No("Settings → Outgoing is no longer shown.");
        }

        var refusal = OpenMicPreviewStateNow() switch
        {
            OpenMicPreviewState.Live => "Open mic is already running: the meter shows it.",
            OpenMicPreviewState.PassThrough => "The call hears your microphone in Pass-through. Switch to Off to test timing.",
            OpenMicPreviewState.Busy => "Stop translating or the headphone test to test timing.",
            OpenMicPreviewState.NoMicrophone => "No microphone is chosen.",
            _ => null,
        };
        if (refusal is not null)
        {
            return IntentAnswer.No(refusal);
        }

        if (previewVisit == visit)
        {
            return IntentAnswer.Yes;
        }

        previewVisit = visit;
        previewFailure = null;
        var opening = capture is null;
        if (DemandMicrophone())
        {
            Reconsider();
        }

        if (opening)
        {
            // Opened for the test alone: it closes the moment the test ends, opened or refused.
            microphoneDemandedOnlyByPreview = !MicrophoneDemandedBeyondPreview;
        }

        if (previewVisit != visit || runningMicrophoneId is null || reportedMicrophoneStream is not { } stream)
        {
            const string Unopened = "The microphone could not be opened.";
            StopOpenMicPreview(Unopened);
            Publish();
            return IntentAnswer.No(Unopened);
        }

        previewStream = stream;
        previewSince = Latest(clock.Now, capturedThrough);
        RememberPreviewStamp(previewSince);
        ResetOpenMicMeterReading();
        Publish();
        return IntentAnswer.Yes;
    }

    private static bool TryVisit(string text, out int visit) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out visit) && visit > 0;

    /// <summary>A saved document while the test runs: frames captured from now on are judged and cut by its choices.</summary>
    private void RememberPreviewStamp(Instant at)
    {
        if (previewVisit is not null)
        {
            previewStamps.Remember(at, new OutgoingStamp(null, SavedOpenMicTiming(), document!.OpenMicSensitivity));
        }
    }

    /// <summary>After each event: the test ends at once when its view, window, page, microphone, or resting off ends.</summary>
    private void KeepOpenMicPreviewToState()
    {
        if (previewVisit is null)
        {
            if (previewFailure is not null && (!OpenMicMeterShown || !OutgoingRestsInOff || microphone is null))
            {
                previewFailure = null;
                Publish();
            }

            return;
        }

        string? failure = null;
        if (!OpenMicMeterShown || openMicMeterVisit != previewVisit || !OutgoingRestsInOff || microphone is null)
        {
            failure = null;
        }
        else if (runningMicrophoneId is null)
        {
            failure = "The microphone went missing.";
        }
        else if (reportedMicrophoneStream != previewStream)
        {
            failure = "The microphone changed during the test.";
        }
        else
        {
            return;
        }

        StopOpenMicPreview(failure);
        Publish();
    }

    private void StopOpenMicPreview(string? failure)
    {
        previewVisit = null;
        previewStream = null;
        previewFailure = failure;
        previewStamps.Reset();
        previewDetector?.Dispose();
        previewDetector = null;
        ResetOpenMicMeterReading();
    }

    private void ResetOpenMicMeterPage()
    {
        openMicMeterVisit = null;
        StopOpenMicPreview(null);
    }

    private void ResetOpenMicMeterReading()
    {
        meterSent = null;
        openMicMeterPeak = 0;
        openMicMeterEnds = 0;
        openMicMeterLastEnd = null;
    }

    private void TakeOpenMicPreview(CapturedBlock block)
    {
        if (previewVisit is null || block.MicrophoneStream != previewStream || block.End <= previewSince)
        {
            return;
        }

        var detector = previewDetector ??= new SpeechDetector(
            at => previewStamps.At(at)!.Timing, thresholdsAt: at => previewStamps.At(at)!.Sensitivity.Thresholds());
        var taken = block.Slice(previewSince, null);
        NoteOpenMicMeterPeak(taken);
        if (detector.Take(taken, ObserveOpenMicPreview) is { } failure)
        {
            SendOpenMicMeter(detector.Progress, live: false, failed: true);
            StopOpenMicPreview(failure);
            Publish();
            return;
        }

        previewStamps.ForgetBefore(detector.UnreportedStart ?? block.End);
        SendOpenMicMeter(detector.Progress, live: false, failed: false);
    }

    // The test's utterances go nowhere: only their ends are shown.
    private bool ObserveOpenMicPreview(SpeechBoundary boundary)
    {
        if (boundary is SpeechEnded ended)
        {
            NoteOpenMicMeterEnd(ended);
        }

        return true;
    }

    /// <summary>The open mic route took a block: the meter shows its detector, the one that cuts the utterances.</summary>
    private void MirrorOpenMicMeter(CapturedBlock block)
    {
        if (!OpenMicMeterShown || speechDetector is null)
        {
            return;
        }

        NoteOpenMicMeterPeak(block);
        SendOpenMicMeter(speechDetector.Progress, live: true, failed: speechDetectionFailure is not null);
    }

    private void NoteOpenMicMeterEnd(SpeechEnded ended)
    {
        if (OpenMicMeterShown)
        {
            openMicMeterEnds++;
            openMicMeterLastEnd = ended;
        }
    }

    private void NoteOpenMicMeterPeak(CapturedBlock block)
    {
        foreach (var sample in block.Samples)
        {
            openMicMeterPeak = Math.Max(openMicMeterPeak, Math.Min(1f, Math.Abs(sample)));
        }
    }

    // A change of phase, or a new end, goes at once; otherwise at most one reading per interval of the clock.
    private void SendOpenMicMeter(SpeechProgress progress, bool live, bool failed)
    {
        if (!OpenMicMeterShown)
        {
            return;
        }

        var through = progress.Through ?? progress.Begun ?? clock.Now;
        var phase = failed ? OpenMicMeterPhase.Failed
            : progress.Begun is null ? OpenMicMeterPhase.Listening
            : progress.QuietSince is null ? OpenMicMeterPhase.Speaking
            : OpenMicMeterPhase.Pause;
        // Between utterances the next one would be stamped with the choices saved now.
        var timing = progress.Begun is null ? SavedOpenMicTiming() : progress.Timing;
        var speech = progress.Begun is { } begun ? Milliseconds(through - begun, timing.Maximum) : 0;
        var pause = phase == OpenMicMeterPhase.Pause ? Milliseconds(through - progress.QuietSince!.Value, timing.Pause) : 0;
        var last = openMicMeterLastEnd;
        var reading = new OpenMicMeterReading(
            meterPageGeneration, openMicMeterVisit!.Value, live, phase, speech, (int)timing.Maximum.TotalMilliseconds,
            pause, (int)timing.Pause.TotalMilliseconds, openMicMeterEnds, last?.Cut,
            last is null ? 0 : (int)(last.Samples.Length * 1000L / CapturedBlock.SampleRate), openMicMeterPeak);
        var now = clock.Now;
        var changed = meterSent is not { } sent || sent.Phase != reading.Phase || sent.Ends != reading.Ends
            || sent.Live != reading.Live || sent.Visit != reading.Visit || sent.PageGeneration != reading.PageGeneration;
        if (!changed && now < nextOpenMicMeter)
        {
            return;
        }

        meterSent = reading;
        nextOpenMicMeter = now + OpenMicMeterInterval;
        openMicMeterPeak = 0;
        listener.OpenMicMeterChanged(reading);
    }

    private static int Milliseconds(TimeSpan elapsed, TimeSpan limit) =>
        (int)Math.Clamp(elapsed.TotalMilliseconds, 0, limit.TotalMilliseconds);
}
