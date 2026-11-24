namespace TranslationPortal.Settings;

/// <summary>A chosen audio endpoint: Windows' identifier for it and the name Windows showed when it was chosen.</summary>
public sealed record DeviceChoice(string Id, string Name);
