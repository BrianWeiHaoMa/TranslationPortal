namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    /// <summary>Saves the open mic sensitivity, used for the user's speech captured afterwards (G9).</summary>
    public SettingsResult SetOpenMicSensitivity(OpenMicSensitivity sensitivity) =>
        Change(document => Enum.IsDefined(sensitivity) ? document with { OpenMicSensitivity = sensitivity } : Refuse(NotASensitivity));

    private const string NotASensitivity = "That is not an open mic sensitivity.";
}
