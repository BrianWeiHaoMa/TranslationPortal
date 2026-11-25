using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>What Directions knows of the things the outgoing modes need, at one moment.</summary>
internal sealed record OutgoingFacts(bool MicrophonePresent, bool VirtualMicrophonePresent, Profile? Profile, IEngine? Engine);

/// <summary>The one home of what each outgoing mode needs (G21) and the microphone's gain in each (the G6 entry).</summary>
internal static class OutgoingNeeds
{
    /// <summary>
    /// Off needs nothing; pass-through, the microphone and the virtual microphone; translating, those, a profile governing
    /// the direction, and an engine that is there, ready, and offers both of the profile's languages.
    /// </summary>
    public static OutgoingLacks Lacks(OutgoingMode mode, OutgoingFacts facts)
    {
        if (mode == OutgoingMode.Off)
        {
            return OutgoingLacks.None;
        }

        var lacks = MicrophoneLack(facts) | (facts.VirtualMicrophonePresent ? OutgoingLacks.None : OutgoingLacks.VirtualMicrophone);
        return mode == OutgoingMode.PassThrough ? lacks : lacks | TranslationLacks(facts);
    }

    public static OutgoingLacks HeadphoneTestLacks(OutgoingFacts facts, bool headphonesPresent) =>
        MicrophoneLack(facts) | TranslationLacks(facts) | (headphonesPresent ? OutgoingLacks.None : OutgoingLacks.Headphones);

    private static OutgoingLacks MicrophoneLack(OutgoingFacts facts) =>
        facts.MicrophonePresent ? OutgoingLacks.None : OutgoingLacks.Microphone;

    private static OutgoingLacks TranslationLacks(OutgoingFacts facts)
    {
        var lacks = OutgoingLacks.None;
        if (facts.Profile is null)
        {
            lacks |= OutgoingLacks.Profile;
        }

        if (facts.Engine is not { IsReady: true })
        {
            lacks |= OutgoingLacks.EngineNotReady;
        }

        if (facts.Engine is { } engine && facts.Profile is { } profile)
        {
            var offered = engine.Languages;
            if (!offered.Contains(profile.UserLanguage) || !offered.Contains(profile.CallLanguage))
            {
                lacks |= OutgoingLacks.EngineLanguage;
            }
        }

        return lacks;
    }

    /// <summary>
    /// 0 in off; 1 in pass-through; in translating, the outgoing original volume in open mic or during a hold,
    /// and 0 otherwise (the G6 entry, G26).
    /// </summary>
    public static double MicrophoneGain(OutgoingMode mode, bool carriesOriginal, double originalVolume) => mode switch
    {
        OutgoingMode.PassThrough => 1,
        OutgoingMode.Translating when carriesOriginal => originalVolume,
        _ => 0,
    };

    /// <summary>Whether the call hears the user's own voice beside the translations: translating, with the original volume above silent (G26).</summary>
    public static bool TranslatingCarriesOwnVoice(OutgoingMode mode, double originalVolume) =>
        mode == OutgoingMode.Translating && originalVolume > 0;

    /// <summary>A refusal's reason: the mode and each thing it lacks.</summary>
    public static string Describe(OutgoingMode mode, OutgoingLacks lacks) => Describe(OutgoingModeNames.Name(mode), lacks);

    public static string Describe(string activity, OutgoingLacks lacks)
    {
        var missing = new List<string>();
        if (lacks.HasFlag(OutgoingLacks.Microphone))
        {
            missing.Add("the microphone");
        }

        if (lacks.HasFlag(OutgoingLacks.VirtualMicrophone))
        {
            missing.Add("the virtual microphone");
        }

        if (lacks.HasFlag(OutgoingLacks.Headphones))
        {
            missing.Add("the headphones");
        }

        if (lacks.HasFlag(OutgoingLacks.Profile))
        {
            missing.Add("a profile");
        }

        if (lacks.HasFlag(OutgoingLacks.EngineNotReady))
        {
            missing.Add("a ready engine");
        }

        if (lacks.HasFlag(OutgoingLacks.EngineLanguage))
        {
            missing.Add("an engine offering both of the profile's languages");
        }

        return $"{activity} needs {string.Join(", ", missing)}.";
    }
}
