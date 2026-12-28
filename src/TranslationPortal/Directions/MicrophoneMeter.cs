using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>A delivery revision and the current capture and chooser lifetimes for displayed readings.</summary>
public sealed record MicrophoneMeterView(long Revision, long SessionRevision, bool Capturing, int? ChooserVisit);

/// <summary>A peak for one view revision and page lifetime.</summary>
public sealed record MicrophoneMeterLevel(long Revision, long PageGeneration, float Peak);

public sealed partial class DirectionsPart
{
    private static readonly TimeSpan MicrophoneUpdateInterval = TimeSpan.FromMilliseconds(40);

    private long? reportedMicrophoneStream;
    private long? meterStream;
    private int? chooserVisit;
    private long meterPageGeneration;
    private bool meterPageAvailable = true;
    private MicrophoneMeterView microphoneMeter = new(0, 0, false, null);
    private Instant meterSince;
    private Instant nextMeterUpdate;
    private float pendingPeak;

    private bool CapturingOutgoing => outgoing.Held is not null || detectedSpeech is not null;

    private bool WantsMicrophoneLevel => meterPageAvailable && meterStream is not null
        && (microphoneMeter.Capturing || chooserVisit is not null);

    internal void HandMicrophoneChooser(int? visit) => thread.Post(() =>
    {
        chooserVisit = visit;
        if (MicrophoneChooserShown)
        {
            DemandMicrophone();
        }

        Publish();
    });

    internal void HandPageUnavailable(long generation) => thread.Post(() =>
    {
        ResetMicrophoneMeterPage(generation, available: false);
        Publish();
    });

    private void ResetMicrophoneMeterPage(long generation, bool available)
    {
        meterPageGeneration = generation;
        meterPageAvailable = available;
        chooserVisit = null;
        ResetOpenMicMeterPage();
        ResetMicrophoneReading();
    }

    private MicrophoneMeterView UpdateMicrophoneMeter(long? stream)
    {
        var capturing = CapturingOutgoing && stream is not null;
        var sessionChanged = stream != meterStream || capturing != microphoneMeter.Capturing;
        if (sessionChanged || chooserVisit != microphoneMeter.ChooserVisit)
        {
            meterStream = stream;
            // Changing views invalidates delivery, but a hold on the same microphone can keep its displayed reading.
            var sessionRevision = microphoneMeter.SessionRevision + (sessionChanged ? 1 : 0);
            microphoneMeter = new MicrophoneMeterView(microphoneMeter.Revision + 1, sessionRevision, capturing, chooserVisit);
            ResetMicrophoneReading();
        }

        return microphoneMeter;
    }

    private void ResetMicrophoneReading()
    {
        meterSince = clock.Now;
        nextMeterUpdate = meterSince;
        pendingPeak = 0;
        router!.SetMicrophoneLevelFrom(WantsMicrophoneLevel || (HeadphoneTestActive && CapturingOutgoing) ? meterSince : null);
    }

    private void OnMicrophoneLevel(MicrophoneReading reading)
    {
        if (HeadphoneTestActive && CapturingOutgoing && reading.StreamNumber == meterStream && reading.First >= meterSince)
        {
            matchInputPeak = Math.Max(matchInputPeak, reading.Peak);
        }

        // A packet can already be on its way when the user opens a view or starts a hold.
        if (!WantsMicrophoneLevel || reading.StreamNumber != meterStream || reading.First < meterSince)
        {
            return;
        }

        pendingPeak = Math.Max(pendingPeak, reading.Peak);
        var now = clock.Now;
        if (now >= nextMeterUpdate)
        {
            listener.MicrophoneLevelChanged(new MicrophoneMeterLevel(microphoneMeter.Revision, meterPageGeneration, pendingPeak));
            nextMeterUpdate = now + MicrophoneUpdateInterval;
            pendingPeak = 0;
        }
    }
}
