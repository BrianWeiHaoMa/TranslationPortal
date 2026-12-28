using System.Text.Json.Nodes;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Five engines in the wire's form, for page checks of a window holding several providers: the composition's own local
/// engine and four providers with names no real provider has, differing in readiness, key state and number of languages.
/// <c>Window.StandInEngineCatalogueTests</c> holds every field to what the composition sends.
/// </summary>
internal static class StandInEngineCatalogue
{
    /// <summary>A provider's stored name, what the window calls it, its key's state, and its languages.</summary>
    public sealed record Provider(string Name, string Label, bool Stored, bool Checked, string LastFour, string[] Languages);

    public static readonly Provider[] Providers =
    [
        new("aurora", "Aurora", Stored: true, Checked: true, "AU12", ["en", "ja", "zh", "ko", "es", "pt", "fr", "de", "ru", "it"]),
        // Long enough to be cut in a narrow row, and stored but unchecked.
        new("brightwave", "Brightwave Speech and Translation Cloud", Stored: true, Checked: false, "BW34", ["en", "ja", "zh", "ko", "es", "fr", "de"]),
        new("cirrus", "Cirrus", Stored: false, Checked: false, "", ["en", "ja", "zh", "ko", "es"]),
        new("dovetail", "Dovetail", Stored: false, Checked: false, "", ["en", "ja", "zh"]),
    ];

    /// <summary>Each provider's engine in the form the view's <c>engines</c> carries.</summary>
    public static JsonObject Engine(Provider provider) => new()
    {
        ["name"] = provider.Name,
        ["label"] = provider.Label,
        ["isLocal"] = false,
        ["ready"] = provider.Stored,
        ["languages"] = new JsonArray([.. provider.Languages.Select(code => (JsonNode)JsonValue.Create(code))]),
        ["about"] = $"{provider.Label}’s speech service, reached with your own key. Anything sent from an utterance goes only to {provider.Label}.",
        ["notReady"] = $"{provider.Label} is not ready: no API key is stored.",
        ["readiedBy"] = $"Enter an API key from {provider.Label} Console under {provider.Label} in Engines.",
        ["rows"] = new JsonObject
        {
            ["getReady"] = $"Paste an API key from {provider.Label} Console",
            ["speed"] = $"Depends on your network and {provider.Label}’s service",
            ["cost"] = $"{provider.Label} charges for each use",
            ["privacy"] = $"Utterances go to {provider.Label}",
            ["costInBrief"] = "Pay per use",
            ["privacyInBrief"] = $"Sent to {provider.Label}",
            ["models"] = $"Recognition {provider.Name}-listen-2, translation {provider.Name}-text-4, voice {provider.Name}-speak-1",
        },
        ["provider"] = new JsonObject
        {
            ["maker"] = provider.Label,
            ["keySource"] = provider.Label + " Console",
            ["rejectedKeyHelp"] = $"In {provider.Label} Console, copy the whole key, and paste it here.",
            ["keyHowTo"] = $"Create a key in {provider.Label} Console.",
            ["keyAddress"] = $"https://{provider.Name}.example/keys",
        },
    };

    /// <summary>
    /// <paramref name="viewMessage"/>, a view the composition sent, with its engines replaced by its own local engine and
    /// the four providers.
    /// </summary>
    public static string WithCatalogue(string viewMessage)
    {
        var view = JsonNode.Parse(viewMessage)!.AsObject();
        var local = view["engines"]!.AsArray().Single(engine => (bool)engine!["isLocal"]!)!.DeepClone();
        view["engines"] = new JsonArray([local, .. Providers.Select(provider => (JsonNode)Engine(provider))]);
        return view.ToJsonString();
    }

    /// <summary>Each provider's key state, as the host sends it before a view.</summary>
    public static IEnumerable<string> KeyStates() => Providers.Select(provider => new JsonObject
    {
        ["type"] = EngineMessages.CloudKeyType,
        ["engine"] = provider.Name,
        ["stored"] = provider.Stored,
        ["checked"] = provider.Checked,
        ["lastFour"] = provider.Stored ? provider.LastFour : null,
        ["busy"] = false,
        ["feedback"] = null,
        ["unreadable"] = false,
    }.ToJsonString());

    /// <summary>
    /// What a page shows the five with: every message <paramref name="sent"/>, each view carrying the catalogue, and the
    /// providers' key states before the first view.
    /// </summary>
    public static IEnumerable<string> Messages(IEnumerable<string> sent)
    {
        var keysSent = false;
        foreach (var message in sent)
        {
            var type = (string?)JsonNode.Parse(message)!["type"];
            if (type == WindowMessages.ViewType)
            {
                if (!keysSent)
                {
                    keysSent = true;
                    foreach (var key in KeyStates())
                    {
                        yield return key;
                    }
                }

                yield return WithCatalogue(message);
            }
            else if (type != EngineMessages.CloudKeyType)
            {
                yield return message;
            }
        }
    }
}
