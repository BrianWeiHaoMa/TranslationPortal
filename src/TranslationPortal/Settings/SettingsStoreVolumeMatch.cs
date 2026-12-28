namespace TranslationPortal.Settings;

// One conditional edit. Cancellation and the final move compete once, after the staging file is closed.
internal sealed class VolumeMatchWrite
{
    private const int Expired = 1, Moving = 2, Moved = 3;
    private int state;

    internal bool Committed => Volatile.Read(ref state) == Moved;
    internal bool Cancelled => Volatile.Read(ref state) == Expired;

    internal void Cancel() => Interlocked.CompareExchange(ref state, Expired, 0);
    internal bool BeginMove() => Interlocked.CompareExchange(ref state, Moving, 0) == 0;
    internal void ConfirmMove() => Volatile.Write(ref state, Moved);
}

public sealed partial class SettingsStore
{
    // The revision travels beside the document, never in it. Even an edit away and back must retire the old offer.
    private long volumeMatchRevision;

    internal long VolumeMatchRevision => Interlocked.Read(ref volumeMatchRevision);

    private void RecordVolumeMatchChange(SettingsDocument next, bool explicitChange)
    {
        if (explicitChange || current.Engine != next.Engine || current.SelectedProfile != next.SelectedProfile
            || current.OutgoingVoiceSpeed != next.OutgoingVoiceSpeed || current.OutgoingOriginalVolume != next.OutgoingOriginalVolume
            || current.Voices != next.Voices)
        {
            Interlocked.Increment(ref volumeMatchRevision);
        }
    }

    internal SettingsResult SaveMatchedVolume(long expectedRevision, double volume, VolumeMatchWrite request) =>
        Change(document => !request.Cancelled && volumeMatchRevision == expectedRevision
            ? document with { OutgoingVoiceVolume = volume }
            : Refuse("The test settings changed. Run another spoken test."), voiceVolumeEdit: true, match: request);
}
