using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The languages' part of the view message, beside <see cref="WindowMessages"/>: <c>profiles.languages</c>, every
/// language some engine offers (G4) with its short code, its name, and whether the selected engine offers it; and
/// <c>engineLanguages</c>, each engine by the name and label the view gives it, with the codes of the languages it offers;
/// and <c>languageLacks</c>, for each route, its governing profile's languages the selected engine lacks, each with its
/// code and name, and the engine offering them (G21), null while it lacks none.
/// </summary>
internal static class LanguageMessages
{
    public static JsonArray Offered(ProfilesView profiles) => new([.. profiles.Offered.Select(language => (JsonNode)new JsonObject
    {
        ["id"] = language.Name(),
        ["label"] = language.Words(),
        ["offered"] = profiles.Languages?.Contains(language) == true,
    })]);

    public static JsonArray ByEngine(ProfilesView profiles) => new([.. profiles.Engines.Select(engine => (JsonNode)new JsonObject
    {
        ["name"] = engine.Engine.Name(),
        ["label"] = WindowMessages.EngineLabel(engine.Engine),
        ["languages"] = new JsonArray([.. engine.Languages.Select(language => (JsonNode)JsonValue.Create(language.Name()))]),
    })]);

    public static JsonObject Lacks(DirectionsView view) => new()
    {
        ["outgoing"] = Lack(LanguageLacks.Of(LanguageRoute.Outgoing, view)),
        ["incoming"] = Lack(LanguageLacks.Of(LanguageRoute.Incoming, view)),
        ["listening"] = Lack(LanguageLacks.Of(LanguageRoute.Listening, view)),
    };

    private static JsonObject? Lack(LanguageLack? lack) => lack is null ? null : new JsonObject
    {
        // Named here too: a language no engine offers any longer is absent from profiles.languages.
        ["languages"] = new JsonArray([.. lack.Lacking.Select(language => (JsonNode)new JsonObject
        {
            ["id"] = language.Name(),
            ["label"] = language.Words(),
        })]),
        ["offeredBy"] = lack.OfferedBy?.Name(),
    };
}
