using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    private long engineChoiceVersion;

    // Read at key submission without making the window wait for a settings write.
    internal long EngineChoiceVersion => Interlocked.Read(ref engineChoiceVersion);

    public SettingsResult ChooseEngine(EngineName engine) =>
        Change(document => document with { Engine = engine }, explicitEngineChoice: true);

    internal SettingsResult? SelectProviderForSavedKey(EngineName provider, long versionAtSubmission, Func<EngineName, bool> isReady)
    {
        lock (gate)
        {
            // An explicit selection or import wins even when it saved the same engine again; a ready engine stays (G1, G23).
            if (engineChoiceVersion != versionAtSubmission || current.Engine == provider || isReady(current.Engine))
            {
                return null;
            }

            return Change(document => document with { Engine = provider });
        }
    }
}
