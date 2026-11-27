namespace TranslationPortal.Settings;

/// <summary>
/// An export file read and checked once (State Export and import): <see cref="Document"/> is what a confirmation saves,
/// exactly, and <see cref="Replaces"/> the saved document it was compared against. A confirmation replaces nothing once
/// another document has been saved since, so what the user saw compared is what is replaced.
/// </summary>
public sealed record SettingsImport(SettingsDocument Document, SettingsDocument Replaces);

/// <summary>An import read, or why the file was refused; exactly one of the two is set.</summary>
public sealed record SettingsImportReading(SettingsImport? Import, string? Refusal);
