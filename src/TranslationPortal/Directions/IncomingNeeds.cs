using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>What Directions knows of the things the incoming direction needs, at one moment.</summary>
internal sealed record IncomingFacts(
    CallAppChoice? CallApp,
    CallAppState? CallAppState,
    bool HeadphonesPresent,
    Profile? Profile,
    IEngine? Engine);

/// <summary>The one home of what the incoming direction needs (G21).</summary>
internal static class IncomingNeeds
{
    /// <summary>
    /// Incoming needs a chosen call app that is running and did not start TranslationPortal, headphones, a profile
    /// governing the incoming direction, and an engine that is ready and offers both of that profile's languages.
    /// </summary>
    public static IncomingLacks Lacks(IncomingFacts facts)
    {
        var lacks = IncomingLacks.None;
        if (facts.CallApp is null)
        {
            lacks |= IncomingLacks.CallAppNotChosen;
        }
        else if (facts.CallAppState == CallAppState.StartedTranslationPortal)
        {
            lacks |= IncomingLacks.CallAppStartedTranslationPortal;
        }
        else if (facts.CallAppState != CallAppState.Present)
        {
            lacks |= IncomingLacks.CallAppNotRunning;
        }

        if (!facts.HeadphonesPresent)
        {
            lacks |= IncomingLacks.Headphones;
        }

        if (facts.Profile is null)
        {
            lacks |= IncomingLacks.Profile;
        }

        if (facts.Engine is not { IsReady: true })
        {
            lacks |= IncomingLacks.EngineNotReady;
        }

        if (facts.Engine is { } engine && facts.Profile is { } profile)
        {
            var offered = engine.Languages;
            if (!offered.Contains(profile.UserLanguage) || !offered.Contains(profile.CallLanguage))
            {
                lacks |= IncomingLacks.EngineLanguage;
            }
        }

        return lacks;
    }

    /// <summary>A refusal's reason naming each thing incoming lacks.</summary>
    public static string Describe(IncomingLacks lacks)
    {
        var missing = new List<string>();
        if (lacks.HasFlag(IncomingLacks.CallAppNotChosen))
        {
            missing.Add("a chosen call app");
        }

        if (lacks.HasFlag(IncomingLacks.CallAppNotRunning))
        {
            missing.Add("the chosen call app running");
        }

        if (lacks.HasFlag(IncomingLacks.CallAppStartedTranslationPortal))
        {
            missing.Add("a call app that did not start TranslationPortal");
        }

        if (lacks.HasFlag(IncomingLacks.CallAppCaptureFailed))
        {
            missing.Add("capture of the chosen call app");
        }

        if (lacks.HasFlag(IncomingLacks.Headphones))
        {
            missing.Add("the headphones");
        }

        if (lacks.HasFlag(IncomingLacks.Profile))
        {
            missing.Add("a profile");
        }

        if (lacks.HasFlag(IncomingLacks.EngineNotReady))
        {
            missing.Add("a ready engine");
        }

        if (lacks.HasFlag(IncomingLacks.EngineLanguage))
        {
            missing.Add("an engine offering both of the profile's languages");
        }

        return $"incoming needs {string.Join(", ", missing)}.";
    }
}
