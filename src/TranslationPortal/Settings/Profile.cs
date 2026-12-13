using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>
/// A named set of the user's language, the call's language, a context, and an optional voice style, empty when none (G16).
/// The id never changes.
/// </summary>
public sealed record Profile(string Id, string Name, Language UserLanguage, Language CallLanguage, string Context, string VoiceStyle = "")
{
    /// <summary>
    /// Whether it is a same-language profile, its user's language and call's language the same: under it nothing is
    /// translated (G17). The one place this is decided.
    /// </summary>
    public bool IsSameLanguage => UserLanguage == CallLanguage;
}
