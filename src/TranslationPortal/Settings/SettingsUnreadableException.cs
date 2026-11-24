namespace TranslationPortal.Settings;

/// <summary><c>settings.json</c> exists but is not a document this build can read whole.</summary>
public sealed class SettingsUnreadableException(string message, Exception? inner = null) : Exception(message, inner);
