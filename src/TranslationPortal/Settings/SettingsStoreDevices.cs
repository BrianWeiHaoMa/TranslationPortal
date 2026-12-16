namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    private long headphonesChoiceVersion;

    // Incremented only when a headphones choice is explicitly saved, so Directions can retry missing headphones on
    // re-selection without unrelated settings saves interrupting AudioRouter's retry backoff.
    internal long HeadphonesChoiceVersion
    {
        get
        {
            lock (gate)
            {
                return headphonesChoiceVersion;
            }
        }
    }

    public SettingsResult ChooseMicrophone(DeviceChoice microphone) =>
        Change(document => document with { Microphone = microphone });

    public SettingsResult ChooseHeadphones(DeviceChoice headphones) =>
        ChangeHeadphonesChoice(() => Change(document => document with { Headphones = headphones }));

    /// <summary>
    /// Chooses Windows' default as both the microphone and the headphones in one replacement, only while neither is
    /// chosen and <paramref name="defaultsEligible"/>, asked under the same gate, says both defaults can serve: a click
    /// made stale by another choice changes nothing.
    /// </summary>
    public SettingsResult UseWindowsDefaults(Func<bool> defaultsEligible)
    {
        ArgumentNullException.ThrowIfNull(defaultsEligible);
        return ChangeHeadphonesChoice(() => Change(document => document.Microphone is not null || document.Headphones is not null
            ? Refuse("A microphone or headphones are already chosen; choose each in Audio instead.")
            : !defaultsEligible()
                ? Refuse("Windows' default microphone and headphones are not both available now; choose each in Audio instead.")
                : document with { Microphone = DeviceChoice.WindowsDefault, Headphones = DeviceChoice.WindowsDefault }));
    }

    private SettingsResult ChangeHeadphonesChoice(Func<SettingsResult> save)
    {
        lock (gate)
        {
            var before = headphonesChoiceVersion;
            var currentBefore = current;
            headphonesChoiceVersion++;
            try
            {
                return save();
            }
            finally
            {
                if (ReferenceEquals(current, currentBefore))
                {
                    headphonesChoiceVersion = before;
                }
            }
        }
    }
}
