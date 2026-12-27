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
        var lacks = ListeningLacks(facts);
        if (!facts.HeadphonesPresent)
        {
            lacks |= IncomingLacks.Headphones;
        }

        if (facts.Engine is { } engine && facts.Profile is { } profile && !engine.Languages.Contains(profile.UserLanguage))
        {
            lacks |= IncomingLacks.EngineLanguage;
        }

        return lacks;
    }

    /// <summary>
    /// Whether <paramref name="facts"/> has a governing profile and engine whose offered languages can stamp utterances
    /// for the active incoming or listening route (G13, G25).
    /// </summary>
    public static bool CanStamp(IncomingFacts facts, bool incomingOn) =>
        facts is { Engine: { } engine, Profile: { } profile }
        && engine.Languages.Contains(profile.CallLanguage)
        && (!incomingOn || engine.Languages.Contains(profile.UserLanguage));

    /// <summary>
    /// Listening needs a chosen call app that is running and did not start TranslationPortal, a profile governing the
    /// incoming direction, and an engine that is ready and offers that profile's call's language (G25). Headphones are
    /// not needed because listening voices nothing.
    /// </summary>
    public static IncomingLacks ListeningLacks(IncomingFacts facts)
    {
        var lacks = CallAppLacks(facts);
        if (facts.Profile is null)
        {
            lacks |= IncomingLacks.Profile;
        }

        if (facts.Engine is not { IsReady: true })
        {
            lacks |= IncomingLacks.EngineNotReady;
        }

        if (facts.Engine is { } engine && facts.Profile is { } profile && !engine.Languages.Contains(profile.CallLanguage))
        {
            lacks |= IncomingLacks.EngineLanguage;
        }

        return lacks;
    }

    internal static IncomingLacks CallAppLacks(IncomingFacts facts)
    {
        if (facts.CallApp is null)
        {
            return IncomingLacks.CallAppNotChosen;
        }

        if (facts.CallAppState == CallAppState.Unverified)
        {
            return IncomingLacks.CallAppUnverified;
        }

        if (facts.CallAppState == CallAppState.StartedTranslationPortal)
        {
            return IncomingLacks.CallAppStartedTranslationPortal;
        }

        return facts.CallAppState != CallAppState.Present ? IncomingLacks.CallAppNotRunning : IncomingLacks.None;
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

        if (lacks.HasFlag(IncomingLacks.CallAppUnverified))
        {
            missing.Add("a call app Windows can verify");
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
