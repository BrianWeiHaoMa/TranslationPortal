namespace TranslationPortal.Directions;

/// <summary>
/// How a run starts (G6): in off, or in pass-through when the user chose that start for this PC and everything
/// pass-through needs under G21 is present when the first settings document arrives, after Audio's first reports and
/// with Audio's own answer for the microphone. Decided once, before the first view and before any intent or key: a
/// device that arrives later leaves the run in off. Neither start is a switch by the user, so neither plays a sound,
/// sets a setback, nor unlocks listening (G25, G30).
/// </summary>
public sealed partial class DirectionsPart
{
    private bool startInPassThrough;
    private bool startSettled;

    private void SettleStartMode()
    {
        if (startSettled)
        {
            return;
        }

        startSettled = true;
        if (!startInPassThrough)
        {
            return;
        }

        DemandMicrophone();
        if (OutgoingNeeds.Lacks(OutgoingMode.PassThrough, Facts()) == OutgoingLacks.None)
        {
            Enter(OutgoingMode.PassThrough);
        }
        else if (capture is not null)
        {
            // Nothing demands the stream opened only to ask, so it closes now rather than after the rest period.
            CloseMicrophoneCapture();
        }
    }
}
