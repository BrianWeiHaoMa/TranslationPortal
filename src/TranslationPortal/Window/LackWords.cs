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

    // What each lack is called once it is no longer missing, for a setback that still names it.
    private static readonly (OutgoingLacks Lack, string Thing)[] Things =
    [
        (OutgoingLacks.Microphone, "Your microphone"),
        (OutgoingLacks.VirtualMicrophone, "The virtual microphone"),
        (OutgoingLacks.Profile, "A profile"),
        (OutgoingLacks.EngineNotReady, "A ready engine"),
        (OutgoingLacks.EngineLanguage, "An engine offering both of the profile's languages"),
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
        foreach (var (lack, thing) in Things)
        {
            if (!(setback.Lacked | now).HasFlag(lack))
            {
                continue;
            }

            yield return (lack, now.HasFlag(lack)
                ? Missing(lack, view)
                : new Words(
                    $"{thing} was missing; it is there now.",
                    now == OutgoingLacks.None ? "Switch again." : "Once nothing else is missing, switch again."));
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

    private static Words Missing(OutgoingLacks lack, DirectionsView view) => lack switch
    {
        OutgoingLacks.Microphone when view.Microphone.Name is { } name => new Words(
            $"Your microphone, {name}, is not connected or is turned off.",
            "Connect it or turn it on in Windows' sound settings, or choose another microphone."),
        OutgoingLacks.Microphone => new Words("No microphone is chosen.", "Choose your microphone."),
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
