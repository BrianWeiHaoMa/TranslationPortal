using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// What the window says something is, and what the user does about it; <see cref="Address"/> is a web address the words
/// name, and <see cref="OfferedBy"/> the engine whose selection the remedy names.
/// </summary>
public sealed record Words(string Says, string Remedy, string? Address = null, EngineName? OfferedBy = null);

/// <summary>
/// The one home of the window's words for what the outgoing direction lacks and for the virtual microphone (G20, G21,
/// P1): each lack has its own words and its own remedy, from what the view says now.
/// </summary>
public static class LackWords
{
    public const string VirtualCableAddress = "https://vb-audio.com/Cable/";
    internal const string HeadphonesRestored = "Your headphones were missing; they are there now.";

    // What each setback says about a prerequisite once it is available again.
    private static readonly (OutgoingLacks Lack, string? Restored)[] Restorations =
    [
        (OutgoingLacks.Microphone, "Your microphone was missing; it is there now."),
        (OutgoingLacks.VirtualMicrophone, "The virtual microphone was missing; it is there now."),
        (OutgoingLacks.Headphones, HeadphonesRestored),
        (OutgoingLacks.Profile, "A profile was missing; it is there now."),
        (OutgoingLacks.EngineNotReady, "A ready engine was missing; it is there now."),
        // Said from the view: the engine now selected and the languages it offers (LanguageRestored).
        (OutgoingLacks.EngineLanguage, null),
    ];

    /// <summary>
    /// The words for a setback, in one fixed order, as things stand in <paramref name="view"/>: each thing that lacked
    /// then, said to be back once it is, and each thing the setback's mode lacks now, so the user learns everything that
    /// stands between them and resuming without a second refusal.
    /// </summary>
    public static IEnumerable<(OutgoingLacks Lack, Words Words, bool Missing)> For(OutgoingSetback setback, DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(setback);
        ArgumentNullException.ThrowIfNull(view);
        return For(setback.Lacked, view.LacksFor(setback.Mode), view, "Switch again.", "Once nothing else is missing, switch again.");
    }

    public static IEnumerable<(OutgoingLacks Lack, Words Words, bool Missing)> For(HeadphoneTestSetback setback, DirectionsView view) =>
        For(setback.Lacked, view.HeadphoneTest.SetbackLacks, view, "Start another test.", "Once the other items are ready, start another test.",
            view.HeadphoneTest.SetbackOutputChanged);

    internal static IEnumerable<(OutgoingLacks Lack, Words Words, bool Missing)> For(VoiceSampleSetback setback, DirectionsView view) =>
        For(setback.Lacked, view.Voices.SampleLacks, view, "Try the sample again.", "Once the other items are ready, try the sample again.",
            view.Voices.SetbackOutputChanged, setback.Engine);

    private static IEnumerable<(OutgoingLacks Lack, Words Words, bool Missing)> For(
        OutgoingLacks lacked, OutgoingLacks now, DirectionsView view, string retry, string retryWhenReady,
        bool outputChanged = false, EngineName? engine = null)
    {
        foreach (var (lack, restored) in Restorations)
        {
            if (!(lacked | now).HasFlag(lack))
            {
                continue;
            }

            var missing = now.HasFlag(lack);
            var explanation = lack == OutgoingLacks.Headphones && outputChanged
                ? "The headphone output became unavailable or changed."
                : restored ?? LanguageRestored(LanguageRoute.Outgoing, view);
            yield return (lack, missing
                ? Missing(lack, view, engine)
                : new Words(explanation, now == OutgoingLacks.None ? retry : retryWhenReady), missing);
        }
    }

    /// <summary>
    /// The virtual microphone: its name as a call app lists it; or, with no VB-CABLE endpoint listed, that none was found,
    /// where to get it, that installing it needs an administrator and may want a restart, as Windows lists no disabled
    /// endpoint, to turn it on if installed, and that nothing more is asked once both devices are on; or, listed but not
    /// present, that it is not working.
    /// </summary>
    public static Words VirtualMicrophone(VirtualMicrophoneView microphone)
    {
        ArgumentNullException.ThrowIfNull(microphone);
        if (microphone.Present)
        {
            return new Words(
                $"The virtual microphone is {microphone.Name ?? "VB-CABLE's recording device"}.",
                string.Empty);
        }

        if (!microphone.CableListed)
        {
            return new Words(
                "No VB-CABLE was found, so there is no virtual microphone.",
                $"Install VB-CABLE from {VirtualCableAddress}; installing it needs administrator rights, and Windows may ask you to restart. "
                + "If it is installed, turn its devices on in Windows' sound settings. This turns ready by itself once both VB-CABLE devices are on.",
                VirtualCableAddress);
        }

        return new Words(
            microphone.Name is { } name ? $"The virtual microphone, {name}, is not working." : "VB-CABLE's virtual microphone is not working.",
            "Check that both of VB-CABLE's devices, playback and recording, are turned on in Windows' sound settings.");
    }

    /// <summary>
    /// Why a choice of Windows' default device counts as missing, in the window's words with its remedy: Windows names no
    /// default, names one of VB-CABLE's endpoints, or names one whose stream does not run; null while it is present or
    /// the choice is not Windows' default.
    /// </summary>
    public static Words? WindowsDefault(AudioDevice device, AudioDeviceView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!view.FollowsWindowsDefault || view.Present)
        {
            return null;
        }

        var (kind, choose) = device == AudioDevice.Microphone
            ? ("microphone", "or choose a microphone in Audio.")
            : ("playback device", "or choose headphones in Audio.");
        return view.WindowsDefault switch
        {
            { Endpoint: { } endpoint } => new Words(
                $"Windows' default {kind}, {endpoint.Name}, is not working.",
                $"Check it in Windows' sound settings, make another one the default, {choose}"),
            { IsVirtualCable: true } => new Words(
                $"Windows' default {kind} is VB-CABLE, which TranslationPortal never uses as your own device.",
                $"Make your own {kind} the default in Windows' sound settings, {choose}"),
            _ => new Words(
                $"Windows has no default {kind}.",
                $"Connect or turn on a {kind} and make it the default in Windows' sound settings, {choose}"),
        };
    }

    internal static Words Missing(OutgoingLacks lack, DirectionsView view, EngineName? engine = null) => lack switch
    {
        OutgoingLacks.Microphone when WindowsDefault(AudioDevice.Microphone, view.Microphone) is { } words => words,
        OutgoingLacks.Headphones when WindowsDefault(AudioDevice.Headphones, view.Headphones) is { } words => words,
        OutgoingLacks.Microphone when view.Microphone.Name is { } name => new Words(
            $"Your microphone, {name}, is not connected or is turned off.",
            "Connect it or turn it on in Windows' sound settings, or choose another microphone in Audio."),
        OutgoingLacks.Microphone => new Words("No microphone is chosen.", "Choose your microphone in Audio."),
        OutgoingLacks.Headphones when view.Headphones.Name is { } name => new Words(
            $"Your headphones, {name}, are not connected or are turned off.",
            "Connect them or turn them on in Windows' sound settings, or choose other headphones in Audio."),
        OutgoingLacks.Headphones => new Words("No headphones are chosen.", "Choose your headphones in Audio."),
        OutgoingLacks.VirtualMicrophone => VirtualMicrophone(view.VirtualMicrophone),
        OutgoingLacks.Profile => new Words("No profile is selected for the outgoing direction.", "Create a profile, or select one in Profiles."),
        OutgoingLacks.EngineNotReady => EngineNotReady(EngineRegistry.Describe(engine ?? view.Engine),
            view.Profiles.Engines.Any(item => item.Engine == (engine ?? view.Engine) && item.KeyUnreadable)),
        OutgoingLacks.EngineLanguage => LanguageMissing(LanguageRoute.Outgoing, view),
        _ => throw new ArgumentOutOfRangeException(nameof(lack), lack, "Not one lack."),
    };

    internal static Words EngineNotReady(EngineDescription engine, bool keyUnreadable) =>
        keyUnreadable ? UnreadableKey(engine.Label) : new(engine.NotReady, engine.ReadiedBy);

    internal static Words UnreadableKey(string label) => new(
        $"Windows can't read the saved {label} key.",
        $"In Engines, choose Retry under {label}, or replace or remove the key.");

    /// <summary>
    /// What a route lacks of its governing profile's languages under the selected engine (G4, G21, G25): each language
    /// lacked, named, and the engine to select instead, named by the host, or another profile when no engine offers them.
    /// </summary>
    internal static Words LanguageMissing(LanguageRoute route, DirectionsView view)
    {
        var selected = WindowMessages.EngineLabel(view.Engine);
        if (LanguageLacks.Of(route, view) is not { } lack)
        {
            return new Words($"{selected} does not offer a language of the profile.", "Choose another profile in Profiles.");
        }

        var names = Listed(lack.Lacking);
        if (lack.OfferedBy is not { } other)
        {
            return new Words($"{selected} does not offer {names}, and no other engine does.", "Choose another profile in Profiles.");
        }

        var them = lack.Lacking.Length == 1 ? "it" : "them";
        return new Words(
            $"{selected} does not offer {names}.",
            $"Select {WindowMessages.EngineLabel(other)} in Engines, which offers {them}, or choose another profile in Profiles.",
            OfferedBy: other);
    }

    /// <summary>What returned once a route no longer lacks a language: the selected engine and the languages it now offers of the governing profile.</summary>
    internal static string LanguageRestored(LanguageRoute route, DirectionsView view)
    {
        var selected = WindowMessages.EngineLabel(view.Engine);
        if (LanguageLacks.Governing(route, view) is not { } profile)
        {
            return $"No profile now needs a language {selected} lacks.";
        }

        var needed = LanguageLacks.Needed(route, profile);
        var what = needed.Length == 1 ? "language" : "languages";
        return $"{selected} offers {Listed(needed)}, the {what} of {profile.Name}.";
    }

    private static string Listed(IReadOnlyList<Language> languages) => languages.Count switch
    {
        1 => languages[0].Words(),
        _ => string.Join(", ", languages.Take(languages.Count - 1).Select(language => language.Words())) + " and " + languages[^1].Words(),
    };
}
