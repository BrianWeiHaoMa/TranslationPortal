using System.Collections.Immutable;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

internal sealed record ProfilesView(ImmutableList<Profile> Items, string? SelectedId, IReadOnlySet<Language>? Languages);

public sealed partial class DirectionsPart
{
    /// <summary>Samples the effective engine at the front of a profile save, before the worker enters Settings.</summary>
    internal async Task<IReadOnlySet<Language>?> ReadProfileLanguages()
    {
        IReadOnlySet<Language>? languages = null;
        thread.Post(() => languages = Facts().Engine?.Languages);
        // The barrier also completes on a Directions fault, which would otherwise drop the catalogue query.
        await thread.Drained().ConfigureAwait(false);
        return languages;
    }
}
