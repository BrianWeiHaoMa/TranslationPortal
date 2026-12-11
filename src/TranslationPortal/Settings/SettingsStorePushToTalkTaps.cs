namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    // The cancel hotkey and the main window's cancel keep working whatever this says (G12).
    public SettingsResult SetPushToTalkTapsCancel(bool cancels) => Change(document => document with { PushToTalkTapsCancel = cancels });
}
