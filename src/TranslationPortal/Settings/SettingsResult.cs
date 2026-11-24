namespace TranslationPortal.Settings;

public enum SettingsOutcome
{
    /// <summary>The new document is in <c>settings.json</c> and was handed to every subscriber.</summary>
    Saved,

    /// <summary>A rule refused the change; nothing changed.</summary>
    Refused,

    /// <summary>The write or the move failed; the file and the running state are as they were.</summary>
    NotSaved,
}

/// <param name="Reason">Why the change was refused or not saved, in words the window can show; null when saved.</param>
/// <param name="ProfileId">The new profile's id, for a profile created.</param>
public sealed record SettingsResult(SettingsOutcome Outcome, string? Reason = null, string? ProfileId = null)
{
    public bool IsSaved => Outcome == SettingsOutcome.Saved;
}
