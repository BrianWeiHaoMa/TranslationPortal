namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    private const string CallAppChangedReason = "The chosen call app changed before it was relocated.";

    /// <summary>
    /// Selects a second profile for the incoming direction, or clears it with null (or by naming the profile already
    /// governing outgoing) so the selected profile governs both directions again (G16).
    /// </summary>
    public SettingsResult SelectIncomingProfile(string? id) =>
        Change(document => id is null || document.FindProfile(id) is not null
            ? document with { IncomingProfileId = id == document.SelectedProfileId ? null : id }
            : Refuse("That profile does not exist."));

    /// <summary>Stores the chosen call app, or clears it with null (G13, P2).</summary>
    public SettingsResult ChooseCallApp(CallAppChoice? callApp) =>
        Change(document => document with { CallApp = callApp });

    /// <summary>
    /// Updates the stored call app's path when an update moves it (G13, State Settings, R5). Writes and publishes a new
    /// document only when <see cref="Current"/>'s call app still matches <paramref name="expected"/> and
    /// <paramref name="newPath"/> differs from its current path; otherwise refuses without writing or changing the
    /// document reference.
    /// </summary>
    public SettingsResult RelocateCallApp(CallAppChoice expected, string newPath)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return Change(document =>
        {
            if (document.CallApp != expected)
            {
                return Refuse(CallAppChangedReason);
            }

            if (string.Equals(expected.Path, newPath, StringComparison.OrdinalIgnoreCase))
            {
                return Refuse("The call app already uses that path.");
            }

            return document with { CallApp = expected with { Path = newPath } };
        });
    }

    public SettingsResult SetIncomingVoiceVolume(double volume) =>
        Change(document => document with { IncomingVoiceVolume = volume });

    public SettingsResult SetIncomingPauseMilliseconds(int milliseconds) =>
        Change(document => document with { IncomingPauseMilliseconds = milliseconds });

    public SettingsResult SetIncomingMaximumMilliseconds(int milliseconds) =>
        Change(document => document with { IncomingMaximumMilliseconds = milliseconds });

    /// <summary>Sets the incoming lag limit in milliseconds, or none with null (G15).</summary>
    public SettingsResult SetIncomingLagLimitMilliseconds(int? milliseconds) =>
        Change(document => document with { IncomingLagLimitMilliseconds = milliseconds });

    public SettingsResult SetListening(bool listening) =>
        Change(document => document with { Listening = listening });
}
