using TranslationPortal.Audio;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private long nextSetbackOccurrence;
    private IncomingSetback? capturedSinceSetback;
    private readonly SetbackOccurrence outgoingOccurrence = new();
    private readonly SetbackOccurrence incomingOccurrence = new();
    private readonly SetbackOccurrence headphoneTestOccurrence = new();
    private readonly SetbackOccurrence voiceSampleOccurrence = new();

    private DirectionsView WithSetbackOccurrences(DirectionsView view) => view with
    {
        SetbackOccurrence = Observe(outgoingOccurrence, view.Setback, (int)view.LacksFor(view.Setback?.Mode ?? OutgoingMode.Off)),
        Incoming = ObserveIncoming(view.Incoming),
        HeadphoneTest = view.HeadphoneTest with
        {
            SetbackOccurrence = Observe(headphoneTestOccurrence, view.HeadphoneTest.Setback, (int)view.HeadphoneTest.SetbackLacks),
        },
        Voices = view.Voices with
        {
            SetbackOccurrence = Observe(voiceSampleOccurrence, sampleSetback, (int)view.Voices.SampleLacks),
        },
    };

    private IncomingView ObserveIncoming(IncomingView incoming)
    {
        // Closing a healthy Listening route does not undo its successful capture of this call app.
        if (incoming.ListeningActive)
        {
            capturedSinceSetback = incoming.Setback;
        }
        else if (listeningCaptureFailed || incoming.CallApp.State != CallAppState.Present)
        {
            capturedSinceSetback = null;
        }

        var recovered = incoming.Setback is not null && ReferenceEquals(incoming.Setback, capturedSinceSetback);
        var captureMissing = incoming.Setback?.Lacked.HasFlag(IncomingLacks.CallAppCaptureFailed) == true && !recovered;
        var missing = captureMissing ? incoming.Lacks | IncomingLacks.CallAppCaptureFailed : incoming.Lacks;
        return incoming with
        {
            CaptureFailureRecovered = recovered,
            SetbackOccurrence = Observe(incomingOccurrence, incoming.Setback, (int)missing),
        };
    }

    private long Observe(SetbackOccurrence previous, object? setback, int missing)
    {
        // Equal facts can come from two separate attempts. New missing bits also reopen a dismissed setback.
        if (setback is not null && (!ReferenceEquals(setback, previous.Event) || (missing & ~previous.Missing) != 0))
        {
            previous.Number = ++nextSetbackOccurrence;
        }

        previous.Event = setback;
        previous.Missing = missing;
        return setback is null ? 0 : previous.Number;
    }

    private sealed class SetbackOccurrence
    {
        public object? Event { get; set; }
        public int Missing { get; set; }
        public long Number { get; set; }
    }
}
