using System.Collections.Immutable;

namespace TranslationPortal.Settings;

public sealed partial class SettingsStore
{
    // A duplicate lands right after its source, where the user made it; a source deleted meanwhile puts it last.
    private static ImmutableList<Profile> PlaceNewProfile(SettingsDocument document, Profile created, string? afterId) =>
        (afterId is null ? null : document.FindProfile(afterId)) is { } source
            ? document.Profiles.Insert(document.Profiles.IndexOf(source) + 1, created)
            : document.Profiles.Add(created);
}
