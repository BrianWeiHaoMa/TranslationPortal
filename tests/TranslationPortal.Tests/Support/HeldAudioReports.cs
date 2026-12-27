using TranslationPortal.Audio;

namespace TranslationPortal.Tests.Support;

/// <summary>Holds Audio's microphone reports back from Directions while <see cref="Holding"/>, as a drain on another thread can.</summary>
internal sealed class HeldAudioReports
{
    private readonly List<Action> held = [];

    public bool Holding { get; set; }

    public bool PublicCallbacksOnly { get; init; }

    public int Released { get; private set; }

    public IAudioListener Between(IAudioListener inner) => new Listener(this, inner);

    private Action? onOptions;

    public async Task WhileDelivering(StandInEndpoint spare, Action act)
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        onOptions = () =>
        {
            entered.Set();
            Assert.True(release.Wait(EventWait.Limit));
        };
        var draining = Task.Run(() => spare.Rename(spare.Endpoint.Name + "!"));
        try
        {
            Assert.True(entered.Wait(EventWait.Limit));
            act();
        }
        finally
        {
            release.Set();
            await draining.WaitAsync(EventWait.Limit);
            onOptions = null;
        }
    }

    public void Release()
    {
        Holding = false;
        Released = held.Count;
        foreach (var report in held)
        {
            report();
        }
    }

    private sealed class Listener(HeldAudioReports owner, IAudioListener inner) : IAudioListener
    {
        public void MicrophoneCaptured(CapturedBlock block) => inner.MicrophoneCaptured(block);

        public void CallAppPresenceChanged(CallAppPresenceReport report, long? callAppStream = null) =>
            inner.CallAppPresenceChanged(report, callAppStream);

        public void MicrophoneLevelMeasured(MicrophoneReading reading) => inner.MicrophoneLevelMeasured(reading);

        public void PresenceChanged(PresenceReport report, long? microphoneStream = null) => inner.PresenceChanged(report, microphoneStream);

        public void DeviceOptionsChanged(AudioDeviceOptions options)
        {
            owner.onOptions?.Invoke();
            inner.DeviceOptionsChanged(options);
        }

        public void VirtualCableListed(VirtualCableListing listing) => inner.VirtualCableListed(listing);

        public void ClipStarted(long clipId, TranslationPortal.Clock.Instant at) => inner.ClipStarted(clipId, at);

        public void ClipEnded(long clipId, ClipEnd end) => inner.ClipEnded(clipId, end);

        void IAudioListener.DevicePresenceChanged(DeviceAnswer answer)
        {
            if (owner.PublicCallbacksOnly)
            {
                inner.PresenceChanged(answer.Report, answer.Report.Device == AudioDevice.Microphone ? answer.Stream : null);
                return;
            }

            if (owner.Holding && answer.Report.Device == AudioDevice.Microphone)
            {
                owner.held.Add(() => inner.DevicePresenceChanged(answer));
                return;
            }

            inner.DevicePresenceChanged(answer);
        }
    }
}
