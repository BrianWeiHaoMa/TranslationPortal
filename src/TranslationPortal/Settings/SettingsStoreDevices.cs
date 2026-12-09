namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    public SettingsResult ChooseMicrophone(DeviceChoice microphone) =>
        Change(document => document with { Microphone = microphone });

    public SettingsResult ChooseHeadphones(DeviceChoice headphones) =>
        Change(document => document with { Headphones = headphones });

    /// <summary>
    /// Chooses Windows' default as both the microphone and the headphones in one replacement, only while neither is
    /// chosen and <paramref name="defaultsEligible"/>, asked under the same gate, says both defaults can serve: a click
    /// made stale by another choice changes nothing.
    /// </summary>
    public SettingsResult UseWindowsDefaults(Func<bool> defaultsEligible)
    {
        ArgumentNullException.ThrowIfNull(defaultsEligible);
        return Change(document => document.Microphone is not null || document.Headphones is not null
            ? Refuse("A microphone or headphones are already chosen; choose each in Audio instead.")
            : !defaultsEligible()
                ? Refuse("Windows' default microphone and headphones are not both available now; choose each in Audio instead.")
                : document with { Microphone = DeviceChoice.WindowsDefault, Headphones = DeviceChoice.WindowsDefault });
    }
}
