using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// Tells two short taps of the push-to-talk hotkey (G12) from the instants its key reports carry, never from the time
/// they are handled. A tap is a press let go within <see cref="LongestTap"/>; a second tap is pressed within
/// <see cref="LongestGap"/> of the first's release. Nothing here delays a hold: each press and release is a hold's as
/// usual (G8), and the pair is judged only once the second tap has ended, so a tap followed by a real hold is no pair.
/// </summary>
internal sealed class PushToTalkTaps
{
    public static readonly TimeSpan LongestTap = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan LongestGap = TimeSpan.FromMilliseconds(300);

    private Instant? pressed;

    // The last finished tap that a second could still follow: its press and its release.
    private (Instant Pressed, Instant Released)? lastTap;

    // While the press being held could be a second tap: the first tap's press.
    private Instant? pairBegan;

    public void Press(Instant at)
    {
        pairBegan = lastTap is { } tap && at >= tap.Released && at - tap.Released <= LongestGap ? tap.Pressed : null;
        lastTap = null;
        pressed = at;
    }

    /// <summary>
    /// The release at <paramref name="at"/>: when it ends a second short tap, the instant the first tap was pressed;
    /// otherwise null. A pair is spent once ended, so a third tap begins anew.
    /// </summary>
    public Instant? Release(Instant at)
    {
        var tapped = pressed is { } press && at >= press && at - press <= LongestTap;
        var began = pairBegan;
        lastTap = tapped && began is null ? (pressed!.Value, at) : null;
        pressed = null;
        pairBegan = null;
        return tapped ? began : null;
    }
}

public sealed partial class DirectionsPart
{
    private readonly PushToTalkTaps pushToTalkTaps = new();

    /// <summary>
    /// A push-to-talk press begins a hold and its release ends it, as ever (G8). A release that ends two short taps,
    /// made while an outgoing or test utterance begun before the first is waiting, in its steps, or being voiced,
    /// is first a cancel (G12): the second tap's hold ends there with the rest, and its release then finds that hold ended.
    /// </summary>
    private void OnPushToTalk(KeyMotion motion, Instant at)
    {
        if (motion == KeyMotion.Press)
        {
            pushToTalkTaps.Press(at);
            BeginHold(at);
            return;
        }

        if (pushToTalkTaps.Release(at) is { } tapsBegan && TapsCancel(tapsBegan))
        {
            Cancel(at);
        }

        EndHold(at);
    }

    // Read at each pair, so turning the setting on or off applies to the next taps; the cancel hotkey and the main
    // window's control ignore it (G12).
    private bool TapsCancel(Instant tapsBegan) =>
        document?.PushToTalkTapsCancel != false
        && (mode == OutgoingMode.Translating || HeadphoneTestActive)
        && outgoing.HoldsWorkBegunBefore(tapsBegan);
}

internal sealed partial class OutgoingUtterances
{
    /// <summary>
    /// Whether an utterance begun before <paramref name="instant"/> is waiting, in its steps, or being voiced: what two
    /// short taps of push-to-talk cancel over (G12). One still being captured, and a monitor copy, are not.
    /// </summary>
    public bool HoldsWorkBegunBefore(Instant instant) =>
        (voicing is { Stopping: false } current && current.Utterance.Begun < instant)
        || inOrder.Any(utterance => utterance.Begun < instant && utterance.Phase != UtterancePhase.Capturing);
}
