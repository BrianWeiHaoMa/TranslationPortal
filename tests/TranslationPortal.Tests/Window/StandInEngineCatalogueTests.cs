using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The stand-in catalogue of five engines speaks the composition's wire: each provider carries exactly the fields, at
/// every depth and of the same kinds, that the composition sends for Gemini, and each key state those of Gemini's.
/// </summary>
public sealed class StandInEngineCatalogueTests
{
    [Fact]
    public void Each_stand_in_provider_and_key_state_has_the_fields_the_composition_sends()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        var sent = rig.Sent.Select(message => JsonNode.Parse(message)!.AsObject()).ToList();
        var view = sent.Last(message => (string?)message["type"] == TranslationPortal.Window.WindowMessages.ViewType);
        var gemini = view["engines"]!.AsArray().Single(engine => (string?)engine!["name"] == "gemini")!;
        var geminiKey = sent.Last(message => (string?)message["type"] == TranslationPortal.Window.EngineMessages.CloudKeyType);

        Assert.Equal(4, StandInEngineCatalogue.Providers.Length);
        foreach (var provider in StandInEngineCatalogue.Providers)
        {
            Assert.Equal(Shape(gemini), Shape(StandInEngineCatalogue.Engine(provider)));
        }

        foreach (var key in StandInEngineCatalogue.KeyStates())
        {
            Assert.Equal(Shape(geminiKey, ignoreNulls: true), Shape(JsonNode.Parse(key)!, ignoreNulls: true));
        }

        var shown = JsonNode.Parse(StandInEngineCatalogue.WithCatalogue(view.ToJsonString()))!["engines"]!.AsArray();
        Assert.Equal(["local", "aurora", "brightwave", "cirrus", "dovetail"], shown.Select(engine => (string?)engine!["name"]));
        Assert.Equal(Shape(view["engines"]![0]!), Shape(shown[0]!));
    }

    // Every field's path with the kind of its value, or, with `ignoreNulls`, its path alone, for fields a state leaves null.
    private static string[] Shape(JsonNode node, bool ignoreNulls = false)
    {
        var paths = new List<string>();
        void Walk(JsonNode? value, string path)
        {
            switch (value)
            {
                case JsonObject item:
                    foreach (var (name, child) in item)
                    {
                        Walk(child, path + "." + name);
                    }

                    break;
                case JsonArray:
                    paths.Add(path + ":array");
                    break;
                case null:
                    paths.Add(ignoreNulls ? path : path + ":null");
                    break;
                default:
                    var kind = value.GetValueKind() is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False ? "bool" : value.GetValueKind().ToString();
                    paths.Add(ignoreNulls ? path : path + ":" + kind);
                    break;
            }
        }

        Walk(node, "");
        return [.. paths.Order(StringComparer.Ordinal)];
    }
}
