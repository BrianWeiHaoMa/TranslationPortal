namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    public SettingsResult ChooseTextSize(TextSize size) =>
        Change(document => Enum.IsDefined(size) ? document with { TextSize = size } : Refuse("That is not a text size."));
}
