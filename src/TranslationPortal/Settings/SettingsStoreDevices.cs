namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    private (long Microphone, long Headphones) deviceChoices;

    // Read alongside each document in Subscribe. Only committed choices retry a stream, even on an equal import.
    internal (long Microphone, long Headphones) DeviceChoices
    {
        get
        {
            lock (gate)
            {
                return deviceChoices;
            }
        }
    }

    public SettingsResult ChooseMicrophone(DeviceChoice microphone) =>
        Change(document => document with { Microphone = microphone }, chooseMicrophone: true);

    public SettingsResult ChooseHeadphones(DeviceChoice headphones) =>
        Change(document => document with { Headphones = headphones }, chooseHeadphones: true);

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
                : document with { Microphone = DeviceChoice.WindowsDefault, Headphones = DeviceChoice.WindowsDefault },
            chooseMicrophone: true, chooseHeadphones: true);
    }

    private void RecordDeviceChoices(bool microphone, bool headphones)
    {
        if (microphone)
        {
            deviceChoices.Microphone++;
        }

        if (headphones)
        {
            deviceChoices.Headphones++;
        }
    }
}
