using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>Audio's start on Windows' own audio system, for a caller that never names the edge, and its shutdown.</summary>
public sealed partial class AudioRouter
{
    private IDisposable? madeEdge;
    private bool shutDown;

    /// <summary>
    /// Starts Audio on Windows' own audio system, reading every instant from <paramref name="clock"/> (R7). The
    /// edge it makes is released at <see cref="Shutdown"/>.
    /// </summary>
    public static AudioRouter StartOnWindows(IClock clock, IAudioListener listener)
    {
        var edge = new WindowsAudioEdge(clock);
        try
        {
            var router = Start(edge, listener);
            router.madeEdge = edge;
            return router;
        }
        catch
        {
            edge.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Closes every stream Audio opened, leaving the virtual microphone silent, and ends its subscription to the edge.
    /// A clip still playing, on either endpoint, is reported ended, lost with its endpoint, before this returns; after that nothing more is
    /// reported and no stream is opened, whatever is called or whatever notice the edge had already raised. Audio
    /// started on Windows also releases the edge it made. Called once the caller has stopped calling, never from the
    /// listener; a second call does nothing.
    /// </summary>
    public void Shutdown()
    {
        RenderLink? oldCable;
        CaptureLink? oldMicrophone;
        HeadphonesLink? oldHeadphones;
        List<CallAppRootLink>? oldCallAppRoots;
        IDisposable? cableRetryWake;
        IDisposable? headphonesRetryWake;
        edge.EndpointsChanged -= EndpointsChanged;
        lock (deviceGate)
        {
            ShutdownCallApp(out oldCallAppRoots);
            lock (stateGate)
            {
                if (shutDown)
                {
                    return;
                }

                shutDown = true;
                CancelAllRetriesLocked(out cableRetryWake, out headphonesRetryWake);
                EndRecordingProgramsLocked();
                (oldCable, cable) = (cable, null);
                (oldMicrophone, microphone) = (microphone, null);
                (oldHeadphones, headphones) = (headphones, null);
                chosen = null;
                headphonesChosen = null;
                var notices = new List<Action<IAudioListener>>();
                oldCable?.Mix?.Lose(notices);
                oldHeadphones?.Mix?.Lose(notices);
                DetachMonitorCopies(notices);
                outbox.PostAll(notices);
                ReleaseSoundsWaiting();
            }

            // Outside the state lock, which the edge's callbacks take: disposing waits for one in progress.
            cableRetryWake?.Dispose();
            headphonesRetryWake?.Dispose();
            oldCable?.Stream?.Dispose();
            oldMicrophone?.Stream?.Dispose();
            oldHeadphones?.Stream?.Dispose();
            DisposeRootLinks(oldCallAppRoots);
        }

        // Returns only once every report, the clip's end included, has reached the listener, even through another
        // thread's drain in progress.
        outbox.CloseAndFlush();
        AwaitRecordingRead();
        madeEdge?.Dispose();
    }

    private bool IsShutDown()
    {
        lock (stateGate)
        {
            return shutDown;
        }
    }
}
