using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The languages' part of the view message, beside <see cref="WindowMessages"/>: <c>profiles.languages</c>, every
/// language some engine offers (G4) with its short code, its name, and whether the selected engine offers it; and
/// <c>engineLanguages</c>, each engine by the name and label the view gives it, with the codes of the languages it offers.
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
}
