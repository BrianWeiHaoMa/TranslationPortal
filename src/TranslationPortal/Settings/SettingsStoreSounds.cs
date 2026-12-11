namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    // Each choice is saved alone: silencing them all leaves the three group choices as they were (G30).
    public SettingsResult SetSoundEffectsSilenced(bool silenced) => Change(document => document with { SoundEffectsSilenced = silenced });

    public SettingsResult SetPressSoundSilenced(bool silenced) => Change(document => document with { PressSoundSilenced = silenced });

    public SettingsResult SetWarningSoundsSilenced(bool silenced) => Change(document => document with { WarningSoundsSilenced = silenced });

    public SettingsResult SetCueVolume(double volume) => Change(document => document with { CueVolume = volume });
}
