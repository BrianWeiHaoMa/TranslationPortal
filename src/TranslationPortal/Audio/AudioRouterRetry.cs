using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Audio;

/// <summary>
/// Growing-interval retries on <see cref="IAudioEdge.Clock"/> for active render endpoints (VB-CABLE's playback side and
/// the chosen headphones) whose stream failed to open, start, or keep running (G6, G13, G21, R7, S7). Every wake runs
/// under <see cref="deviceGate"/> and checks its generation and shutdown flag so stale wakes never reopen a replaced,
/// absent, or shut-down endpoint and never disturb a healthy stream.
/// </summary>
public sealed partial class AudioRouter
{
    // Growing intervals (above the 1 s virtual-microphone session poll) so transient reconnects recover quickly without
    // spinning WASAPI while another program holds the endpoint exclusively.
    private static readonly TimeSpan[] RenderRetryDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(16),
        TimeSpan.FromSeconds(30),
    ];

    private readonly RetrySlot cableRetry = new(AudioDevice.VirtualMicrophone);
    private readonly RetrySlot headphonesRetry = new(AudioDevice.Headphones);

    /// <summary>
    /// Under deviceGate: reconciles VB-CABLE's playback stream against <paramref name="active"/>, reports its listing
    /// and presence, and keeps its retry wake aligned with whether it is active yet not running.
    /// </summary>
    private void ReconcileCable(IReadOnlyList<AudioEndpoint> active, bool fromRetryWake)
    {
        var playback = active.FirstOrDefault(endpoint => endpoint.Flow == EndpointFlow.Render && endpoint.CableSide == VirtualCableSide.Playback);
        var listing = VirtualCableListing.Of(active);

        RenderLink? oldCable = null;
        lock (stateGate)
        {
            if (cable is not null && (cable.Failed || cable.EndpointId != playback?.Id))
            {
                oldCable = cable;
                cable = null;
                var notices = new List<Action<IAudioListener>>();
                oldCable.Mix?.Lose(notices);
                EndMonitorCopies(notices);
                outbox.PostAll(notices);
            }
        }

        oldCable?.Stream?.Dispose();
        if (playback is not null && CurrentCable() is null)
        {
            OpenCable(playback.Id);
        }

        lock (stateGate)
        {
            var cableRunning = cable is { Failed: false, Running: true };
            ReportListing(listing);
            ReportCable(cableRunning && listing.MicrophoneName is not null);
        }

        UpdateRetry(cableRetry, playback?.Id, fromRetryWake, resetBackoff: false);
    }

    // Under deviceGate: reconciles VB-CABLE alone on its retry wake so another endpoint's backoff is undisturbed.
    private void ReconcileCableOnly(bool fromRetryWake)
    {
        if (IsShutDown())
        {
            return;
        }

        ReconcileCable(edge.ActiveEndpoints(), fromRetryWake);
    }

    // Under deviceGate: reconciles the headphones alone on a choice or retry wake so VB-CABLE's backoff is undisturbed.
    private void ReconcileHeadphonesOnly(bool answer, bool fromRetryWake, bool resetBackoff)
    {
        if (IsShutDown())
        {
            return;
        }

        var devices = SnapshotDevices();
        ReconcileHeadphones(devices, answer, fromRetryWake, resetBackoff);
        ReportDeviceOptions(devices);
    }

    // Under deviceGate: arms or cancels a render endpoint's retry wake after reconciliation, reading stream health
    // under stateGate so a stream failure racing between reconciliation and UpdateRetry never loses its retry wake.
    private void UpdateRetry(RetrySlot slot, string? activeEndpointId, bool fromRetryWake, bool resetBackoff)
    {
        int step;
        IDisposable? cancelWake = null;
        lock (stateGate)
        {
            if (shutDown)
            {
                return;
            }

            var streamRunning = slot.Device == AudioDevice.VirtualMicrophone
                ? cable is { Failed: false, Running: true }
                : RunningHeadphones() is not null;
            if (activeEndpointId is null || streamRunning)
            {
                cancelWake = ResetRetrySlotLocked(slot);
                step = -1;
            }
            else if (resetBackoff || slot.EndpointId != activeEndpointId)
            {
                step = 0;
            }
            else if (fromRetryWake || slot.Wake is not null)
            {
                step = Math.Min(slot.Step + 1, RenderRetryDelays.Length - 1);
            }
            else
            {
                step = 0;
            }
        }

        if (step < 0)
        {
            cancelWake?.Dispose();
            return;
        }

        ArmRetry(slot, activeEndpointId!, step, failedLink: null);
    }

    // Called from StreamFailed outside stateGate when a previously running render stream failed asynchronously.
    private void ScheduleRetryAfterFailure(RetrySlot slot, Link failedLink) =>
        ArmRetry(slot, failedLink.EndpointId, step: 0, failedLink: failedLink);

    private void ArmRetry(RetrySlot slot, string endpointId, int step, Link? failedLink)
    {
        long generation;
        IDisposable? oldWake;
        lock (stateGate)
        {
            if (shutDown || !StillOwnsFailedLinkLocked(slot, failedLink))
            {
                return;
            }

            oldWake = slot.Wake;
            slot.Wake = null;
            slot.EndpointId = endpointId;
            slot.Step = step;
            generation = ++slot.Generation;
        }

        oldWake?.Dispose();
        var wake = WakeWithoutReentry(RenderRetryDelays[step], () => OnRetryWake(slot, generation));
        var disposeNew = false;
        lock (stateGate)
        {
            if (shutDown || slot.Generation != generation || !StillOwnsFailedLinkLocked(slot, failedLink))
            {
                disposeNew = true;
            }
            else
            {
                slot.Wake = wake;
            }
        }

        if (disposeNew)
        {
            wake.Dispose();
        }
    }

    // An overdue WakeAt calls back inline. Never take deviceGate on a failing render thread that shutdown
    // can join, or recordingReadGate while arming the session poll under stateGate.
    private IDisposable WakeWithoutReentry(TimeSpan delay, Action action)
    {
        var armingThreadId = Environment.CurrentManagedThreadId;
        var arming = true;
        var wake = edge.Clock.WakeAt(edge.Clock.Now + delay, () =>
        {
            if (Volatile.Read(ref arming) && Environment.CurrentManagedThreadId == armingThreadId)
            {
                ThreadPool.QueueUserWorkItem(_ => action());
            }
            else
            {
                action();
            }
        });
        Volatile.Write(ref arming, false);
        return wake;
    }

    // Under stateGate, during Shutdown.
    private void CancelAllRetriesLocked(out IDisposable? cableWake, out IDisposable? headphonesWake)
    {
        cableWake = ResetRetrySlotLocked(cableRetry);
        headphonesWake = ResetRetrySlotLocked(headphonesRetry);
    }

    private static IDisposable? ResetRetrySlotLocked(RetrySlot slot)
    {
        var oldWake = slot.Wake;
        slot.Wake = null;
        slot.EndpointId = null;
        slot.Step = 0;
        slot.Generation++;
        return oldWake;
    }

    private bool StillOwnsFailedLinkLocked(RetrySlot slot, Link? failedLink) =>
        failedLink is null
        || (slot.Device == AudioDevice.VirtualMicrophone ? ReferenceEquals(cable, failedLink) : ReferenceEquals(headphones, failedLink));

    private void OnRetryWake(RetrySlot slot, long generation)
    {
        lock (stateGate)
        {
            if (shutDown || slot.Generation != generation)
            {
                return;
            }
        }

        lock (deviceGate)
        {
            lock (stateGate)
            {
                if (shutDown || slot.Generation != generation)
                {
                    return;
                }
            }

            if (slot.Device == AudioDevice.VirtualMicrophone)
            {
                ReconcileCableOnly(fromRetryWake: true);
            }
            else
            {
                ReconcileHeadphonesOnly(answer: false, fromRetryWake: true, resetBackoff: false);
            }
        }

        outbox.Drain();
    }

    private sealed class RetrySlot(AudioDevice device)
    {
        public AudioDevice Device { get; } = device;

        public IDisposable? Wake { get; set; }

        public string? EndpointId { get; set; }

        public int Step { get; set; }

        public long Generation { get; set; }
    }
}
