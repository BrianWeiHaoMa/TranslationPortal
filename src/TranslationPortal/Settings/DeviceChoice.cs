namespace TranslationPortal.Settings;

/// <summary>
/// A chosen audio endpoint: Windows' identifier for it and the name Windows showed when it was chosen; or
/// <see cref="WindowsDefault"/>, whichever endpoint Windows names as its default of that kind for sound other than
/// communications, which stores no identifier or name (Composition Audio, presence; G23, G31).
/// </summary>
public sealed record DeviceChoice(string Id, string Name)
{
    /// <summary>The choice that follows Windows' default device of its kind; never VB-CABLE's (Composition Audio, presence).</summary>
    public static DeviceChoice WindowsDefault { get; } = new(string.Empty, string.Empty) { FollowsWindowsDefault = true };

    /// <summary>Whether this is <see cref="WindowsDefault"/> rather than one endpoint.</summary>
    public bool FollowsWindowsDefault { get; private init; }
}
