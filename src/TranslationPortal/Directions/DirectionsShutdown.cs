using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// An explicit Quit, as one event on Directions' thread (R1): nothing the user starts afterwards takes effect, every
/// preparation is dropped, a headphone test and listening stop, and each direction that was on goes off with its own
/// sound (G30). It is no switch by the user: listening stays as locked as it was (G25).
/// </summary>
public sealed partial class DirectionsPart
{
    private const string Quitting = "TranslationPortal is quitting.";

    private bool shuttingDown;

    /// <summary>
    /// From any thread: begins the quit, once. Completes once each Off sound it plays has been handed to Audio, on
    /// Directions' thread, or at once when Directions has already closed.
    /// </summary>
    internal Task ShutDown()
    {
        // Continuations run where the sounds were handed, before Directions takes its next event.
        var handed = new TaskCompletionSource();
        if (!thread.Post(() =>
            {
                EnterShutdown();
                handed.SetResult();
            }))
        {
            handed.SetResult();
        }

        return handed.Task;
    }

    // A key while the Off sounds play neither switches, holds, cancels, nor sounds.
    private void OnKeyUnlessQuitting(HotkeyAction hotkey, KeyMotion motion, Instant at)
    {
        if (!shuttingDown)
        {
            OnKey(hotkey, motion, at);
        }
    }

    private void EnterShutdown()
    {
        if (shuttingDown)
        {
            return;
        }

        shuttingDown = true;
        AbandonRoutePreparation();
        AbandonSelectionPreparation();
        AbandonStartupPreparation();
        EndHeadphoneTest();
        StopReplay();
        ExitListening(clearFailedPreparation: true);
        // Not CommitSwitch or SwitchIncoming: a user's switch may unlock or reconsider listening, which a quit never does (G25).
        setback = null;
        if (Enter(OutgoingMode.Off))
        {
            PlayModeSound(OutgoingMode.Off);
        }

        if (incomingOn)
        {
            incomingSetback = null;
            EnterIncomingOff();
            PlayIncomingModeSound(on: false);
        }

        Publish();
    }
}
