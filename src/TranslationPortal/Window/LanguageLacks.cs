using System.Collections.Immutable;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The route a language lack is judged on: outgoing (translating and the headphone test, under the selected profile),
/// incoming (under its own profile or the selected one), and listening (that profile's call language alone, G25).
/// </summary>
internal enum LanguageRoute
{
    Outgoing,
    Incoming,
    Listening,
}

/// <summary>
/// The languages of a route's governing profile that the selected engine lacks, in the profile's order, and the first
/// other engine offering every one of them, null when none does.
/// </summary>
internal sealed record LanguageLack(ImmutableArray<Language> Lacking, EngineName? OfferedBy);

/// <summary>
/// The one home of which languages a route lacks under the selected engine and which engine offers them (G4, G21, G25),
/// read from the view's profiles and each registered engine's languages; <see cref="LackWords"/> words it.
/// </summary>
internal static class LanguageLacks
{
    public static LanguageLack? Of(LanguageRoute route, DirectionsView view)
    {
        if (view.Profiles.Languages is not { } offered || Governing(route, view) is not { } profile)
        {
            return null;
        }

        ImmutableArray<Language> lacking = [.. Needed(route, profile).Where(language => !offered.Contains(language))];
        if (lacking.IsEmpty)
        {
            return null;
        }

        var offering = view.Profiles.Engines.FirstOrDefault(engine => engine.Engine != view.Engine && lacking.All(engine.Languages.Contains));
        return new LanguageLack(lacking, offering?.Engine);
    }

    /// <summary>The profile governing <paramref name="route"/> now (G16); the view's incoming id is none when it equals the selected one.</summary>
    public static Profile? Governing(LanguageRoute route, DirectionsView view)
    {
        var profiles = view.Profiles;
        var id = route == LanguageRoute.Outgoing ? profiles.SelectedId : profiles.IncomingId ?? profiles.SelectedId;
        return id is null ? null : profiles.Items.Find(profile => profile.Id == id);
    }

    /// <summary>The languages <paramref name="route"/> needs of <paramref name="profile"/>: both, or listening's call language alone.</summary>
    public static ImmutableArray<Language> Needed(LanguageRoute route, Profile profile) => route == LanguageRoute.Listening
        ? [profile.CallLanguage]
        : [.. new[] { profile.UserLanguage, profile.CallLanguage }.Distinct()];
}
