using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>
/// The headphones (Composition Audio): the playback endpoint the user chose, never VB-CABLE's, opened as a stream of its
/// own with its presence reported at every change. Clips play on it several at once, each with its start, its end, and
/// a stop by its identifier, and the product's sounds play beside them; all of it only while the headphones are
/// present (G30), and none of it ever reaches the virtual microphone (R2): nothing here touches the cable's stream.
/// </summary>
public sealed partial class AudioRouter
{
    private HeadphonesLink? headphones;
    private DeviceChoice? headphonesChosen;
    private PresenceReport? headphonesReported;
    private readonly List<TaskCompletionSource> soundsWaiting = [];

    /// <summary>
    /// The headphones the user chose, from each settings document; null when none are. Audio opens them, answers with
    /// their presence, and reports every change of it until others are chosen.
    /// </summary>
    public void ChooseHeadphones(DeviceChoice? choice)
    {
        lock (deviceGate)
        {
            lock (stateGate)
            {
                if (choice != headphonesChosen)
                {
                    headphonesChosen = choice;
                    headphonesReported = null;
                }
            }

            Reconcile(answerMicrophone: false, answerHeadphones: true);
        }

        outbox.Drain();
    }

    /// <summary>
    /// Plays one clip on the headphones beside whatever plays there. With the headphones missing it ends lost at once and
    /// is never kept for their return. Refused while a clip with its identifier has not ended, on either endpoint.
    /// </summary>
    public void PlayOnHeadphones(Clip clip)
    {
        CheckClip(clip);
        HeadphonesLink? link;
        lock (stateGate)
        {
            RefuseClipIdInUse(clip.Id);
            link = RunningHeadphones();
        }

        // Converted outside the lock, so a long clip never holds up the edge's render thread.
        var converted = link is null ? null : Convert(clip, link.Mix!.Format);
        lock (stateGate)
        {
            RefuseClipIdInUse(clip.Id);
            if (link is null || link != RunningHeadphones())
            {
                outbox.Post(listener => listener.ClipEnded(clip.Id, ClipEnd.LostWithEndpoint));
            }
            else
            {
                var notices = new List<Action<IAudioListener>>();
                link.Mix!.Play(clip.Id, converted!, notices, clip.LatestStart);
                outbox.PostAll(notices);
            }
        }

        outbox.Drain();
    }

    /// <summary>Hands the headphones nothing more of that one clip; one already ended, or any other, is left alone.</summary>
    public void StopOnHeadphones(long clipId)
    {
        lock (stateGate)
        {
            var notices = new List<Action<IAudioListener>>();
            headphones?.Mix?.Stop(clipId, notices);
            monitorCopies.Find(copy => copy.Id == clipId)?.Stop();
            EndMonitorCopies(notices);
            outbox.PostAll(notices);
        }

        outbox.Drain();
    }

    /// <summary>The most a sound's samples are scaled by: twice as loud as made, still short of full scale.</summary>
    public const double MaxSoundGain = 2.0;

    /// <summary>
    /// Plays the sound on the headphones at once, beside whatever plays there, its samples scaled by
    /// <paramref name="gain"/> (1 plays it as made). True when the headphones took it; false when they are missing, and
    /// then it never plays.
    /// </summary>
    public bool PlaySound(ProductSound sound, double gain)
    {
        if (!Enum.IsDefined(sound))
        {
            throw new ArgumentOutOfRangeException(nameof(sound), sound, "Not a sound this build has.");
        }

        // Written negated so that NaN is refused too; a sound asked for is never silent.
        if (!(gain > 0 && gain <= MaxSoundGain))
        {
            throw new ArgumentOutOfRangeException(nameof(gain), gain, "A sound's gain is above 0 and at most 2.");
        }

        HeadphonesLink? link;
        lock (stateGate)
        {
            link = RunningHeadphones();
        }

        if (link is null)
        {
            return false;
        }

        var converted = Convert(new Clip(0, ProductSounds.Samples(sound), ProductSounds.SampleRate, gain), link.Mix!.Format);
        lock (stateGate)
        {
            if (link != RunningHeadphones())
            {
                return false;
            }

            link.Mix!.PlaySound(converted);
            return true;
        }
    }

    /// <summary>
    /// Completes once every sound the headphones took so far has played to its last sample, or can no longer play: at
    /// once when none is playing or the headphones are missing, and when they go missing or Audio shuts down. A sound
    /// reports nothing else (a clip's end is reported on its own), so this is how a quit lets the Off sound finish (G30).
    /// </summary>
    public Task SoundsPlayed()
    {
        lock (stateGate)
        {
            if (RunningHeadphones()?.Mix?.HasSounds != true)
            {
                return Task.CompletedTask;
            }

            var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            soundsWaiting.Add(waiting);
            return waiting.Task;
        }
    }

    /// <summary>Under stateGate, wherever the headphones' sounds can end or be lost: frees what waits once none can play.</summary>
    private void ReleaseSoundsWaiting()
    {
        if (soundsWaiting.Count == 0 || RunningHeadphones()?.Mix?.HasSounds == true)
        {
            return;
        }

        foreach (var waiting in soundsWaiting)
        {
            waiting.TrySetResult();
        }

        soundsWaiting.Clear();
    }

    /// <summary>
    /// Under stateGate: the headphones while present, their stream started and not failed. Before its start succeeds
    /// they take nothing, so nothing handed while they were missing can play once they come back (G30).
    /// </summary>
    private HeadphonesLink? RunningHeadphones() => headphones is { Running: true, Failed: false, Mix: not null } ? headphones : null;

    /// <summary>Under stateGate: one identifier names one clip, so a report or a stop can never be taken for another's.</summary>
    private void RefuseClipIdInUse(long clipId)
    {
        if (cable?.Mix?.ClipId == clipId || headphones?.Mix?.HasClip(clipId) == true
            || monitorCopies.Exists(copy => copy.Id == clipId))
        {
            throw new InvalidOperationException("A clip with that identifier has not ended.");
        }
    }

    /// <summary>
    /// Under deviceGate: brings the headphones' stream in line with what Windows lists, as <see cref="Reconcile"/> does
    /// for the other devices, and reports their presence.
    /// </summary>
    private void ReconcileHeadphones(AudioDeviceOptions devices, bool answer)
    {
        DeviceChoice? choice;
        lock (stateGate)
        {
            choice = headphonesChosen;
        }

        var meant = devices.Resolve(AudioDevice.Headphones, choice);
        HeadphonesLink? old = null;
        lock (stateGate)
        {
            if (headphones is not null && (headphones.Failed || headphones.EndpointId != meant?.Id))
            {
                old = headphones;
                headphones = null;
                var notices = new List<Action<IAudioListener>>();
                old.Mix?.Lose(notices);
                DetachMonitorCopies(notices);
                outbox.PostAll(notices);
                ReleaseSoundsWaiting();
            }
        }

        old?.Stream?.Dispose();
        if (meant is not null && CurrentHeadphones() is null)
        {
            OpenHeadphones(meant.Id);
        }

        if (choice is not null)
        {
            lock (stateGate)
            {
                ReportHeadphones(RunningHeadphones() is not null, answer);
            }
        }
    }

    private HeadphonesLink? CurrentHeadphones()
    {
        lock (stateGate)
        {
            return headphones;
        }
    }

    private void OpenHeadphones(string endpointId)
    {
        var link = new HeadphonesLink(this, endpointId);
        if (Open(() => edge.OpenRender(endpointId, link)) is not { } stream)
        {
            return;
        }

        lock (stateGate)
        {
            link.Stream = stream;
            link.Mix = new HeadphonesMix(stream.Format);
            headphones = link;
        }

        StartOrClose(link);
        lock (stateGate)
        {
            link.Running = !link.Failed;
            if (link.Running)
            {
                AttachMonitorCopies(stream.Format);
            }
        }
    }

    private void ReportHeadphones(bool present, bool answer) =>
        ReportDevicePresence(AudioDevice.Headphones, headphonesChosen, present ? headphones!.EndpointId : null, answer, ref headphonesReported);

    /// <summary>Under stateGate, once the headphones' stream failed: what played there is lost, and they are missing.</summary>
    private void HeadphonesFailed()
    {
        var notices = new List<Action<IAudioListener>>();
        headphones!.Mix?.Lose(notices);
        DetachMonitorCopies(notices);
        outbox.PostAll(notices);
        ReleaseSoundsWaiting();
        ReportHeadphones(false, answer: false);
    }

    private void FillHeadphones(HeadphonesLink link, Span<float> frames, RenderTiming timing)
    {
        // Expire pending clips and drain their notices before filling the render buffer, repeating while an expiry
        // callback enqueues another already-expired clip, so any stop requested by a callback takes effect before a
        // sample of the stopped clip or monitor copy is written.
        for (var pass = 0; pass < 16; pass++)
        {
            var expired = false;
            lock (stateGate)
            {
                if (link == headphones && !link.Failed && link.Mix is { } mix)
                {
                    var notices = new List<Action<IAudioListener>>();
                    mix.ExpirePending(timing, notices);
                    if (notices.Count > 0)
                    {
                        outbox.PostAll(notices);
                        expired = true;
                    }
                }
                else
                {
                    frames.Clear();
                    return;
                }
            }

            if (!expired)
            {
                break;
            }

            outbox.Drain();
        }

        var expiredDuringFill = false;
        lock (stateGate)
        {
            if (link == headphones && !link.Failed && link.Mix is { } mix)
            {
                var firstFrame = mix.FilledFrames;
                var notices = new List<Action<IAudioListener>>();
                mix.Fill(frames, timing, notices);
                if (link.Running)
                {
                    FillMonitor(frames, mix.Format, firstFrame);
                }

                if (notices.Count > 0)
                {
                    outbox.PostAll(notices);
                    expiredDuringFill = true;
                }
            }
            else
            {
                frames.Clear();
            }
        }

        if (expiredDuringFill)
        {
            outbox.Drain();
        }
    }

    private void HeadphonesPlayed(HeadphonesLink link, long frame, Instant at)
    {
        lock (stateGate)
        {
            if (link != headphones || link.Failed)
            {
                return;
            }

            var notices = new List<Action<IAudioListener>>();
            link.Mix?.Played(frame, at, notices);
            MonitorPlayed(frame, at, notices);
            outbox.PostAll(notices);
            ReleaseSoundsWaiting();
        }

        outbox.Drain();
    }

    private sealed class HeadphonesLink(AudioRouter router, string endpointId) : Link(router, endpointId), IRenderSource
    {
        public HeadphonesMix? Mix { get; set; }

        /// <summary>Its stream started; set once, under stateGate.</summary>
        public bool Running { get; set; }

        public void Fill(Span<float> frames, RenderTiming timing) => Router.FillHeadphones(this, frames, timing);

        public void Played(long frame, Instant at) => Router.HeadphonesPlayed(this, frame, at);

        void IRenderSource.Failed() => Failure();
    }
}
