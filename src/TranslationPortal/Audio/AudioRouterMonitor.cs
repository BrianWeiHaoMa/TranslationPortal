using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

public sealed partial class AudioRouter
{
    private readonly List<MonitorPlayback> monitorCopies = [];
    private float monitorVolume;

    /// <summary>Changes the gain of future headphone fills for the outgoing monitor, including a clip already playing.</summary>
    public void SetMonitorVolume(double volume)
    {
        CheckGain(volume, nameof(volume));
        lock (stateGate)
        {
            if (monitorVolume == 0 || volume == 0)
            {
                foreach (var copy in monitorCopies)
                {
                    copy.SkipWhileSilent();
                }
            }

            monitorVolume = (float)volume;
            var notices = new List<Action<IAudioListener>>();
            EndMonitorCopies(notices);
            outbox.PostAll(notices);
        }

        outbox.Drain();
    }

    private void TakeMonitorCopy(long id, Clip original, ClipPlayback source, int cableRate)
    {
        var copy = new MonitorPlayback(id, original, source, cableRate);
        if (RunningHeadphones()?.Mix is { } mix)
        {
            copy.Attach(mix.Format);
        }

        monitorCopies.Add(copy);
    }

    private void AttachMonitorCopies(AudioFormat format)
    {
        foreach (var copy in monitorCopies)
        {
            copy.Attach(format);
        }
    }

    private void DetachMonitorCopies(List<Action<IAudioListener>> notices)
    {
        foreach (var copy in monitorCopies)
        {
            copy.Detach();
        }

        EndMonitorCopies(notices);
    }

    private void FillMonitor(Span<float> frames, AudioFormat format, long firstFrame)
    {
        foreach (var copy in monitorCopies)
        {
            var handed = copy.Fill(frames, format.Channels, firstFrame, monitorVolume);
            frames = frames[(handed * format.Channels)..];
            firstFrame += handed;
            if (frames.IsEmpty || copy.HasMoreToHand(monitorVolume))
            {
                break;
            }
        }
    }

    private void MonitorPlayed(long frame, Instant at, List<Action<IAudioListener>> notices)
    {
        foreach (var copy in monitorCopies)
        {
            copy.Played(frame, at, notices);
        }

        EndMonitorCopies(notices);
    }

    private void EndMonitorCopies(List<Action<IAudioListener>> notices)
    {
        monitorCopies.RemoveAll(copy =>
        {
            if (copy.EndWhenDrained(monitorVolume) is not { } end)
            {
                return false;
            }

            notices.Add(listener => listener.ClipEnded(copy.Id, end));
            return true;
        });
    }
}
