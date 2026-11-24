using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>A named set of the user's language, the call's language, and a context (G16). The id never changes.</summary>
public sealed record Profile(string Id, string Name, Language UserLanguage, Language CallLanguage, string Context);
