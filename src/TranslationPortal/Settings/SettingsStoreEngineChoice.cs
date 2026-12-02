using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    private long engineChoiceVersion;

    // Read at key submission without making the window wait for a settings write.
    internal long EngineChoiceVersion => Interlocked.Read(ref engineChoiceVersion);

    public SettingsResult ChooseEngine(EngineName engine) =>
        Change(document => document with { Engine = engine }, explicitEngineChoice: true);

    internal SettingsResult? SelectGeminiForSavedKey(long versionAtSubmission, Func<bool> localIsReady)
    {
        lock (gate)
        {
            // An explicit selection or import wins even when it saved Local again.
            if (engineChoiceVersion != versionAtSubmission || current.Engine != EngineName.Local || localIsReady())
            {
                return null;
            }

            return Change(document => document with { Engine = EngineName.Gemini });
        }
    }
}
