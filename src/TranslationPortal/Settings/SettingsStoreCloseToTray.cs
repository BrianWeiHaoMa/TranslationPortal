namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    public SettingsResult SetCloseToTray(bool on) => Change(document => document with { CloseToTray = on });
}
