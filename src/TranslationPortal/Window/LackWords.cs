using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>What the window says something is, and what the user does about it; <see cref="Address"/> is a web address the words name.</summary>
public sealed record Words(string Says, string Remedy, string? Address = null);

/// <summary>
/// The one home of the window's words for what the outgoing direction lacks and for the virtual microphone (G20, G21,
/// P1): each lack has its own words and its own remedy, from what the view says now.
/// </summary>
public static class LackWords
{
    public const string VirtualCableAddress = "https://vb-audio.com/Cable/";

    // What each setback says about a prerequisite once it is available again.
    private static readonly (OutgoingLacks Lack, string Restored)[] Restorations =
    [
        (OutgoingLacks.Microphone, "Your microphone was missing; it is there now."),
        (OutgoingLacks.VirtualMicrophone, "The virtual microphone was missing; it is there now."),
        (OutgoingLacks.Headphones, "The headphone output became unavailable or changed."),
        (OutgoingLacks.Profile, "A profile was missing; it is there now."),
        (OutgoingLacks.EngineNotReady, "A ready engine was missing; it is there now."),
        (OutgoingLacks.EngineLanguage, "An engine offering both of the profile's languages was missing; it is there now."),
    ];

    /// <summary>
    /// The words for a setback, in one fixed order, as things stand in <paramref name="view"/>: each thing that lacked
    /// then, said to be back once it is, and each thing the setback's mode lacks now, so the user learns everything that
    /// stands between them and resuming without a second refusal.
    /// </summary>
    public static IEnumerable<(OutgoingLacks Lack, Words Words)> For(OutgoingSetback setback, DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(setback);
        ArgumentNullException.ThrowIfNull(view);
        var now = setback.Mode == OutgoingMode.PassThrough ? view.PassThroughLacks : view.TranslatingLacks;
        return For(setback.Lacked, now, view, "Switch again.", "Once nothing else is missing, switch again.");
    }

    public static IEnumerable<(OutgoingLacks Lack, Words Words)> For(HeadphoneTestSetback setback, DirectionsView view) =>
        For(setback.Lacked, view.HeadphoneTest.Lacks, view, "Start another test.", "Once the other items are ready, start another test.");

    private static IEnumerable<(OutgoingLacks Lack, Words Words)> For(
        OutgoingLacks lacked, OutgoingLacks now, DirectionsView view, string retry, string retryWhenReady)
    {
        foreach (var (lack, restored) in Restorations)
        {
            if (!(lacked | now).HasFlag(lack))
            {
                continue;
            }

            yield return (lack, now.HasFlag(lack)
                ? Missing(lack, view)
                : new Words(restored, now == OutgoingLacks.None ? retry : retryWhenReady));
        }
    }

    /// <summary>
    /// The virtual microphone: its name as a call app lists it; or, with no VB-CABLE endpoint listed, that none was found,
    /// where to get it, and, as Windows lists no disabled endpoint, to turn it on if installed; or, listed but not
    /// present, that it is not working.
    /// </summary>
    public static Words VirtualMicrophone(VirtualMicrophoneView microphone)
    {
        ArgumentNullException.ThrowIfNull(microphone);
        if (microphone.Present)
        {
            return new Words(
                $"The virtual microphone is {microphone.Name ?? "VB-CABLE's recording device"}.",
                "Choose it as the microphone in your call app.");
        }

        if (!microphone.CableListed)
        {
            return new Words(
                "No VB-CABLE was found, so there is no virtual microphone.",
                $"Install VB-CABLE from {VirtualCableAddress}. If it is installed, turn its devices on in Windows' sound settings.",
                VirtualCableAddress);
        }

        return new Words(
            microphone.Name is { } name ? $"The virtual microphone, {name}, is not working." : "VB-CABLE's virtual microphone is not working.",
            "Check that both of VB-CABLE's devices, playback and recording, are turned on in Windows' sound settings.");
    }

    internal static Words Missing(OutgoingLacks lack, DirectionsView view) => lack switch
    {
        OutgoingLacks.Microphone when view.Microphone.Name is { } name => new Words(
            $"Your microphone, {name}, is not connected or is turned off.",
            "Connect it or turn it on in Windows' sound settings, or choose another microphone."),
        OutgoingLacks.Microphone => new Words("No microphone is chosen.", "Choose your microphone."),
        OutgoingLacks.Headphones when view.Headphones.Name is { } name => new Words(
            $"Your headphones, {name}, are not connected or are turned off.",
            "Connect them or turn them on in Windows' sound settings, or choose other headphones in Audio Devices."),
        OutgoingLacks.Headphones => new Words("No headphones are chosen.", "Choose your headphones in Audio Devices."),
        OutgoingLacks.VirtualMicrophone => VirtualMicrophone(view.VirtualMicrophone),
        OutgoingLacks.Profile => new Words("No profile is selected for the outgoing direction.", "Create a profile, or select one."),
        OutgoingLacks.EngineNotReady when view.Engine == EngineName.Gemini => new Words(
            "Gemini is not ready: no API key is stored.", "Enter an API key for Gemini from Google AI Studio."),
        OutgoingLacks.EngineNotReady => new Words(
            "The local engine is not ready: its models are not downloaded.", "Download the local engine's models."),
        OutgoingLacks.EngineLanguage => new Words(
            $"{WindowMessages.EngineLabel(view.Engine)} does not offer both of the profile's languages.",
            "Choose a profile in languages it offers, or another engine."),
        _ => throw new ArgumentOutOfRangeException(nameof(lack), lack, "Not one lack."),
    };
}
